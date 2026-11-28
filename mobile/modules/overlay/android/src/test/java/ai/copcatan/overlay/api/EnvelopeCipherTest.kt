package ai.copcatan.overlay.api

import java.math.BigInteger
import java.security.KeyFactory
import java.security.KeyPair
import java.security.KeyPairGenerator
import java.security.Signature
import java.security.spec.ECGenParameterSpec
import java.security.spec.PKCS8EncodedKeySpec
import java.security.spec.X509EncodedKeySpec
import org.json.JSONObject
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** Zarf v1: Node ile üretilen ve sunucunun da açtığı vektörle baytı baytına uyum (ADR-053). */
class EnvelopeCipherTest {
  private val vector: JSONObject =
    JSONObject(checkNotNull(javaClass.classLoader?.getResource("envelope-v1-vector.json")).readText())

  private fun ephemeral(): KeyPair {
    val factory = KeyFactory.getInstance("EC")
    return KeyPair(
      factory.generatePublic(X509EncodedKeySpec(B64.decode(vector.getString("ephSpki")))),
      factory.generatePrivate(PKCS8EncodedKeySpec(B64.decode(vector.getString("ephPkcs8")))),
    )
  }

  @Test
  fun `istek vektorle ayni sifreli metni uretir ve yanit acilir`() {
    val (sealed, session) = EnvelopeCipher.seal(
      serverPublicKey = vector.getString("serverSpki"),
      kid = vector.getString("kid"),
      plaintext = vector.getString("reqPlain").toByteArray(),
      method = vector.getString("method"),
      path = vector.getString("path"),
      nowMs = vector.getLong("ts"),
      ephemeral = ephemeral(),
      rid = vector.getString("rid"),
      iv = B64.decode(vector.getString("reqIv")),
    )
    assertEquals(vector.getString("ephSpki"), sealed.epk)
    assertEquals(vector.getString("reqCt"), sealed.ct)

    val response = session.open(
      vector.getString("rid"), vector.getLong("respTs"), vector.getString("respIv"), vector.getString("respCt"),
    )
    assertEquals(vector.getString("respPlain"), String(response))
  }

  @Test(expected = Exception::class)
  fun `yanit baska zaman damgasiyla acilmaz`() {
    val (_, session) = EnvelopeCipher.seal(
      vector.getString("serverSpki"), vector.getString("kid"), ByteArray(1), vector.getString("method"),
      vector.getString("path"), vector.getLong("ts"), ephemeral(), vector.getString("rid"), B64.decode(vector.getString("reqIv")),
    )
    session.open(vector.getString("rid"), vector.getLong("respTs") + 1, vector.getString("respIv"), vector.getString("respCt"))
  }

  @Test
  fun `zarf anahtari imzasi sabit anahtarla dogrulanir`() {
    val signing = KeyPairGenerator.getInstance("EC").apply { initialize(ECGenParameterSpec("secp256r1")) }.generateKeyPair()
    val key = EnvelopeKey("kid-1", vector.getString("serverSpki"), 1_900_000_000, "")
    val signer = Signature.getInstance("SHA256withECDSA")
    signer.initSign(signing.private)
    signer.update(EnvelopeCipher.keySignaturePayload(key.kid, key.publicKey, key.expiresAt))
    val signed = key.copy(signature = B64.encode(derToP1363(signer.sign())))
    val pinned = B64.encode(signing.public.encoded)

    assertTrue(EnvelopeCipher.verifyKey(signed, pinned))
    assertFalse(EnvelopeCipher.verifyKey(signed.copy(expiresAt = key.expiresAt + 1), pinned))
    val other = KeyPairGenerator.getInstance("EC").apply { initialize(ECGenParameterSpec("secp256r1")) }.generateKeyPair()
    assertFalse(EnvelopeCipher.verifyKey(signed, B64.encode(other.public.encoded)))
  }

  @Test
  fun `istek ozeti sunucu bicimindedir`() {
    val hash = ApiClient.requestHash("post", "/v1/suggestions/refine", "device-1", "{}".toByteArray())
    val expected = java.security.MessageDigest.getInstance("SHA-256")
      .digest("POST\n/v1/suggestions/refine\ndevice-1\n{}".toByteArray())
    assertArrayEquals(expected, B64.decode(hash))
  }

  companion object {
    /** DER (SEQUENCE{INTEGER r, INTEGER s}) → r||s 64 bayt. */
    fun derToP1363(der: ByteArray): ByteArray {
      var offset = 2
      fun next(): ByteArray {
        val length = der[offset + 1].toInt()
        val value = BigInteger(1, der.copyOfRange(offset + 2, offset + 2 + length))
        offset += 2 + length
        val raw = value.toByteArray().let { if (it.size > 32) it.copyOfRange(it.size - 32, it.size) else it }
        return ByteArray(32 - raw.size) + raw
      }
      return next() + next()
    }
  }
}
