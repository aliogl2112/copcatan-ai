package ai.copcatan.overlay.api

import java.math.BigInteger
import java.security.KeyFactory
import java.security.KeyPair
import java.security.KeyPairGenerator
import java.security.PublicKey
import java.security.SecureRandom
import java.security.Signature
import java.security.spec.ECGenParameterSpec
import java.security.spec.X509EncodedKeySpec
import java.util.Base64
import javax.crypto.Cipher
import javax.crypto.KeyAgreement
import javax.crypto.Mac
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

/** Base64url, dolgu yok (sunucu `WebEncoders` ile aynı). */
internal object B64 {
  fun encode(bytes: ByteArray): String = Base64.getUrlEncoder().withoutPadding().encodeToString(bytes)

  fun decode(value: String): ByteArray = Base64.getUrlDecoder().decode(value)
}

/** İmzalı sunucu genel anahtarı (`GET /v1/suggestions/envelope-key`). */
internal data class EnvelopeKey(val kid: String, val publicKey: String, val expiresAt: Long, val signature: String)

internal data class SealedRequest(
  val kid: String,
  val epk: String,
  val rid: String,
  val ts: Long,
  val iv: String,
  val ct: String,
)

/** Yanıtı açmak için istek başına oturum; [close] yanıt anahtarını sıfırlar. */
internal class EnvelopeSession(
  val kid: String,
  val rid: String,
  val method: String,
  val path: String,
  private val responseKey: ByteArray,
) : AutoCloseable {
  fun open(rid: String, ts: Long, iv: String, ct: String): ByteArray {
    require(rid == this.rid) { "Yanıt bu isteğe ait değil" }
    return EnvelopeCipher.open(responseKey, iv, ct, EnvelopeCipher.aad("resp", kid, this.rid, ts, method, path))
  }

  override fun close() = responseKey.fill(0)

  override fun toString(): String = "EnvelopeSession(rid=$rid)"
}

/**
 * Zarf v1 istemcisi (§8, ADR-019, ADR-053): istek başına geçici ECDH P-256 → HKDF-SHA256 (salt = rid, info = etiket +
 * epk) → AES-256-GCM. AAD = etiket + yön + kid + rid + ts + metot/yol. Sunucunun `EnvelopeCrypto` sınıfıyla baytı baytına
 * uyumludur; çapraz dil vektörü testte doğrulanır.
 */
internal object EnvelopeCipher {
  const val VERSION = 1
  private const val LABEL = "copcatan-envelope-v1"
  private const val IV_LENGTH = 12
  private const val TAG_BITS = 128
  private val random = SecureRandom()

  fun aad(direction: String, kid: String, rid: String, ts: Long, method: String, path: String): ByteArray =
    "$LABEL\n$direction\n$kid\n$rid\n$ts\n${method.uppercase()} $path".toByteArray(Charsets.UTF_8)

  fun keySignaturePayload(kid: String, publicKey: String, expiresAt: Long): ByteArray =
    "copcatan-envelope-key-v1\n$kid\n$publicKey\n$expiresAt".toByteArray(Charsets.UTF_8)

  /** ES256 imzası P1363 (r||s, 64 bayt); [signingKeySpki] uygulamaya sabitlenmiş genel anahtar. */
  fun verifyKey(key: EnvelopeKey, signingKeySpki: String): Boolean = runCatching {
    val verifier = Signature.getInstance("SHA256withECDSA")
    verifier.initVerify(publicKey(B64.decode(signingKeySpki)))
    verifier.update(keySignaturePayload(key.kid, key.publicKey, key.expiresAt))
    verifier.verify(p1363ToDer(B64.decode(key.signature)))
  }.getOrDefault(false)

  fun seal(
    serverPublicKey: String,
    kid: String,
    plaintext: ByteArray,
    method: String,
    path: String,
    nowMs: Long,
    ephemeral: KeyPair = newEphemeral(),
    rid: String = B64.encode(ByteArray(18).also(random::nextBytes)),
    iv: ByteArray = ByteArray(IV_LENGTH).also(random::nextBytes),
  ): Pair<SealedRequest, EnvelopeSession> {
    val agreement = KeyAgreement.getInstance("ECDH")
    agreement.init(ephemeral.private)
    agreement.doPhase(publicKey(B64.decode(serverPublicKey)), true)
    val shared = agreement.generateSecret()
    val epk = ephemeral.public.encoded
    val requestKey = hkdf(shared, rid, "$LABEL req\n".toByteArray(Charsets.UTF_8) + epk)
    val responseKey = hkdf(shared, rid, "$LABEL resp\n".toByteArray(Charsets.UTF_8) + epk)
    shared.fill(0)
    try {
      val ct = encrypt(requestKey, iv, plaintext, aad("req", kid, rid, nowMs, method, path))
      return SealedRequest(kid, B64.encode(epk), rid, nowMs, B64.encode(iv), B64.encode(ct)) to
        EnvelopeSession(kid, rid, method.uppercase(), path, responseKey)
    } finally {
      requestKey.fill(0)
    }
  }

  fun open(key: ByteArray, iv: String, ct: String, aad: ByteArray): ByteArray {
    val ivBytes = B64.decode(iv)
    require(ivBytes.size == IV_LENGTH) { "Zarf biçimi geçersiz" }
    return gcm(Cipher.DECRYPT_MODE, key, ivBytes, B64.decode(ct), aad)
  }

  internal fun encrypt(key: ByteArray, iv: ByteArray, plaintext: ByteArray, aad: ByteArray): ByteArray =
    gcm(Cipher.ENCRYPT_MODE, key, iv, plaintext, aad)

  /**
   * Tek GCM noktası. IV tekrarı olamaz: anahtar her istekte geçici ECDH'den yeniden türetilir ve her anahtarla
   * yalnızca bir kez (istek veya yanıt) şifreleme yapılır; IV ayrıca SecureRandom'dan gelir (ADR-053).
   */
  private fun gcm(mode: Int, key: ByteArray, iv: ByteArray, input: ByteArray, aad: ByteArray): ByteArray {
    val cipher = Cipher.getInstance("AES/GCM/NoPadding") // nosemgrep: kotlin.lang.security.gcm-detection.gcm-detection
    cipher.init(mode, SecretKeySpec(key, "AES"), GCMParameterSpec(TAG_BITS, iv)) // nosemgrep: kotlin.lang.security.gcm-detection.gcm-detection
    cipher.updateAAD(aad)
    return cipher.doFinal(input)
  }

  /** HKDF-SHA256 (RFC 5869), 32 bayt çıktı: tek genişletme bloğu yeterli. */
  internal fun hkdf(ikm: ByteArray, salt: String, info: ByteArray): ByteArray {
    val extract = Mac.getInstance("HmacSHA256")
    extract.init(SecretKeySpec(salt.toByteArray(Charsets.UTF_8), "HmacSHA256"))
    val prk = extract.doFinal(ikm)
    val expand = Mac.getInstance("HmacSHA256")
    expand.init(SecretKeySpec(prk, "HmacSHA256"))
    prk.fill(0)
    return expand.doFinal(info + byteArrayOf(1))
  }

  private fun newEphemeral(): KeyPair =
    KeyPairGenerator.getInstance("EC").apply { initialize(ECGenParameterSpec("secp256r1")) }.generateKeyPair()

  private fun publicKey(spki: ByteArray): PublicKey = KeyFactory.getInstance("EC").generatePublic(X509EncodedKeySpec(spki))

  private fun p1363ToDer(signature: ByteArray): ByteArray {
    require(signature.size == 64) { "ES256 imzası 64 bayt olmalı" }
    fun integer(part: ByteArray): ByteArray {
      val bytes = BigInteger(1, part).toByteArray()
      return byteArrayOf(0x02, bytes.size.toByte()) + bytes
    }
    val body = integer(signature.copyOfRange(0, 32)) + integer(signature.copyOfRange(32, 64))
    return byteArrayOf(0x30, body.size.toByte()) + body
  }
}
