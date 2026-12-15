package ai.copcatan.overlay.api

import ai.copcatan.overlay.capture.CapturedImage
import ai.copcatan.overlay.model.AnalysisMode
import ai.copcatan.overlay.model.AnalyzeOutcome
import ai.copcatan.overlay.model.AnalyzeRequest
import ai.copcatan.overlay.model.ChatTarget
import ai.copcatan.overlay.model.FailureReason
import ai.copcatan.overlay.model.Gender
import ai.copcatan.overlay.model.NormalizedPoint
import ai.copcatan.overlay.model.ProfileScreenOutcome
import ai.copcatan.overlay.model.RefineAction
import ai.copcatan.overlay.model.RefineOutcome
import ai.copcatan.overlay.model.Suggestion
import ai.copcatan.overlay.model.Tone
import java.nio.ByteBuffer
import java.security.KeyFactory
import java.security.KeyPairGenerator
import java.security.spec.ECGenParameterSpec
import java.security.spec.X509EncodedKeySpec
import javax.crypto.KeyAgreement
import kotlinx.coroutines.runBlocking
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/** Sahte sunucu zarfı gerçekten açar ve mühürler; istemcinin wire biçimi ve eşlemesi denetlenir (ADR-053). */
class RemoteSuggestionSourceTest {
  private class FakeServer(
    private val serverTimeMs: Long? = null,
    private val respond: (path: String, plaintext: ByteArray) -> Pair<Int, String>,
  ) : HttpTransport {
    private val pair = KeyPairGenerator.getInstance("EC").apply { initialize(ECGenParameterSpec("secp256r1")) }.generateKeyPair()
    val requests = mutableListOf<Triple<String, Map<String, String>, ByteArray>>()
    var lastPlaintext: ByteArray = ByteArray(0)

    override fun send(method: String, url: String, headers: Map<String, String>, body: ByteArray?): HttpResponse {
      val path = url.removePrefix(BASE)
      requests += Triple(path, headers, body ?: ByteArray(0))
      if (method == "GET") {
        val key = JSONObject().put("kid", "k1").put("alg", "ES256").put("public_key", B64.encode(pair.public.encoded))
          .put("expires_at", 4_000_000_000L).put("signature", "")
        serverTimeMs?.let { key.put("server_time", it) }
        return HttpResponse(200, key.toString().toByteArray())
      }
      val envelope = JSONObject(String(checkNotNull(body)))
      if (serverTimeMs != null && kotlin.math.abs(envelope.getLong("ts") - serverTimeMs) > 300_000) {
        return HttpResponse(400, """{"code":"envelope_stale"}""".toByteArray())
      }
      val epk = B64.decode(envelope.getString("epk"))
      val agreement = KeyAgreement.getInstance("ECDH")
      agreement.init(pair.private)
      agreement.doPhase(KeyFactory.getInstance("EC").generatePublic(X509EncodedKeySpec(epk)), true)
      val shared = agreement.generateSecret()
      val rid = envelope.getString("rid")
      val reqKey = EnvelopeCipher.hkdf(shared, rid, "copcatan-envelope-v1 req\n".toByteArray() + epk)
      val respKey = EnvelopeCipher.hkdf(shared, rid, "copcatan-envelope-v1 resp\n".toByteArray() + epk)
      lastPlaintext = EnvelopeCipher.open(
        reqKey, envelope.getString("iv"), envelope.getString("ct"),
        EnvelopeCipher.aad("req", envelope.getString("kid"), rid, envelope.getLong("ts"), method, path),
      )
      val (status, json) = respond(path, lastPlaintext)
      if (status != 200) return HttpResponse(status, json.toByteArray())
      val iv = ByteArray(12) { it.toByte() }
      val ts = 1_000L
      val ct = EnvelopeCipher.encrypt(respKey, iv, json.toByteArray(), EnvelopeCipher.aad("resp", "k1", rid, ts, method, path))
      val sealed = JSONObject().put("v", 1).put("rid", rid).put("ts", ts).put("iv", B64.encode(iv)).put("ct", B64.encode(ct))
      return HttpResponse(200, sealed.toString().toByteArray())
    }
  }

  private fun source(
    server: FakeServer,
    signingKey: String? = null,
    requireSigned: Boolean = false,
    integrity: String? = "pi",
    nowMs: () -> Long = System::currentTimeMillis,
  ) =
    RemoteSuggestionSource(
      ApiClient(
        config = { ApiConfig(BASE, "device-1", signingKey) },
        requireSignedKey = requireSigned,
        transport = server,
        accessToken = { "access" },
        integrity = { Result.success(integrity) },
        nowMs = nowMs,
      ),
    )

  private fun header(frame: ByteArray): JSONObject {
    val length = ByteBuffer.wrap(frame, 0, 4).int
    return JSONObject(String(frame, 4, length))
  }

  private val okAnalysis = JSONObject()
    .put("status", "ok").put("detected_mode", "chat").put("other_party_signal", "uncomfortable")
    .put("speaker_confidence", "low").put("goal_status", "blocked").put("context_token", "ctx-1")
    .put(
      "suggestions",
      org.json.JSONArray()
        .put(JSONObject().put("id", "s1").put("tone", "arkadasca").put("text", "Merhaba"))
        .put(JSONObject().put("id", "s2").put("tone", "flortoz").put("text", "Hey"))
        .put(JSONObject().put("id", "s3").put("tone", "curetkar").put("text", "Selam")),
    )
    .put("turns", org.json.JSONArray().put(JSONObject().put("speaker", "other").put("text_short", "x")))
    .toString()

  @Test
  fun `analiz cercevesi, basliklar ve yanit eslemesi`() = runBlocking {
    val server = FakeServer { _, _ -> 200 to okAnalysis }
    val image = CapturedImage(byteArrayOf(9, 8, 7), 10, 20)
    val outcome = source(server).analyze(
      image,
      AnalyzeRequest(AnalysisMode.CHAT, null, "tr", false, ChatTarget.SELECTED, NormalizedPoint(0.25f, 0.5f), userGender = Gender.MALE),
    ) as AnalyzeOutcome.Success

    val frame = server.lastPlaintext
    val head = header(frame)
    assertEquals("tr", head.getString("language"))
    assertEquals("selected", head.getString("target"))
    assertEquals(0.25, head.getJSONObject("selected_point").getDouble("x"), 1e-6)
    assertTrue(head.isNull("other_party_age"))
    assertFalse(head.has("goal"))
    assertEquals("male", head.getString("user_gender"))
    assertFalse(head.has("other_gender"))
    assertEquals(listOf<Byte>(9, 8, 7), frame.takeLast(3))

    val (path, headers, body) = server.requests.last()
    assertEquals(RemoteSuggestionSource.ANALYZE, path)
    assertEquals("Bearer access", headers["Authorization"])
    assertEquals("device-1", headers["X-Device-Id"])
    assertEquals("pi", headers["X-Play-Integrity"])
    assertTrue(ApiClient.requestHash("POST", path, "device-1", body).isNotEmpty())

    assertEquals(listOf(Tone.FRIENDLY, Tone.FLIRTY, Tone.BOLD), outcome.suggestions.map { it.tone })
    assertEquals("ctx-1", outcome.contextToken)
    assertNull(outcome.detectedMode)
    assertTrue(outcome.repair)
    assertNull(outcome.previewReadout)
  }

  @Test
  fun `cihaz saati bir saat geride olsa da zarf sunucu saatiyle muhurlenir`() = runBlocking {
    val serverTime = 1_797_281_901_000L
    val server = FakeServer(serverTimeMs = serverTime) { _, _ -> 200 to okAnalysis }
    val outcome = source(server, nowMs = { serverTime - 3_600_000L })
      .analyze(CapturedImage(byteArrayOf(1), 1, 1), AnalyzeRequest(AnalysisMode.IMAGE, 25, "tr", false))
    assertTrue(outcome is AnalyzeOutcome.Success)
    val sealedTs = JSONObject(String(server.requests.last().third)).getLong("ts")
    assertTrue(kotlin.math.abs(sealedTs - serverTime) < 1_000)
  }

  @Test
  fun `tahmini yas araligi yalnizca model tahmininde ve yetiskin bantta doner`() = runBlocking {
    suspend fun band(age: String, source: String): String? {
      val body = JSONObject(okAnalysis.toString()).put("other_party_age_band", age).put("age_source", source).toString()
      val outcome = source(FakeServer { _, _ -> 200 to body })
        .analyze(CapturedImage(byteArrayOf(1), 1, 1), AnalyzeRequest(AnalysisMode.IMAGE, null, "tr", false))
      return (outcome as AnalyzeOutcome.Success).estimatedAgeBand
    }
    assertEquals("25-34", band("25-34", "estimated"))
    assertNull(band("25-34", "user"))
    assertNull(band("unknown", "estimated"))
  }

  @Test
  fun `Integrity kapaliyken baslik gonderilmez`() = runBlocking {
    val server = FakeServer { _, _ -> 200 to okAnalysis }
    source(server, integrity = null).analyze(CapturedImage(byteArrayOf(1), 1, 1), AnalyzeRequest(AnalysisMode.IMAGE, 25, "en", false))
    assertNull(server.requests.last().second["X-Play-Integrity"])
  }

  @Test
  fun `402 magaza, sinir ve desteklenmeyen ekran eslenir`() = runBlocking {
    val request = AnalyzeRequest(AnalysisMode.IMAGE, null, "tr", false)
    val credits = FakeServer { _, _ -> 402 to """{"code":"insufficient_credits"}""" }
    assertEquals(
      AnalyzeOutcome.Failure(FailureReason.INSUFFICIENT_CREDITS),
      source(credits).analyze(CapturedImage(byteArrayOf(1), 1, 1), request),
    )
    val boundary = FakeServer { _, _ -> 200 to """{"status":"boundary","exit_advice":"Kibarca kapat"}""" }
    assertEquals(AnalyzeOutcome.Boundary("Kibarca kapat"), source(boundary).analyze(CapturedImage(byteArrayOf(1), 1, 1), request))
    val unsupported = FakeServer { _, _ -> 200 to """{"status":"unsupported","suggestions":[]}""" }
    assertEquals(
      AnalyzeOutcome.Failure(FailureReason.UNSUPPORTED),
      source(unsupported).analyze(CapturedImage(byteArrayOf(1), 1, 1), request),
    )
  }

  @Test
  fun `release imza anahtari olmadan zarf anahtarina guvenmez ve istek gondermez`() = runBlocking {
    val server = FakeServer { _, _ -> 200 to okAnalysis }
    val outcome = source(server, signingKey = null, requireSigned = true)
      .analyze(CapturedImage(byteArrayOf(1), 1, 1), AnalyzeRequest(AnalysisMode.IMAGE, null, "tr", false))
    assertEquals(AnalyzeOutcome.Failure(FailureReason.UNAVAILABLE), outcome)
    assertTrue(server.requests.none { it.first == RemoteSuggestionSource.ANALYZE })
  }

  @Test
  fun `ton duzeltme`() = runBlocking {
    val server = FakeServer { _, _ ->
      200 to """{"status":"ok","suggestion":{"id":"s9","tone":"arkadasca","text":"Yeni"},"context_token":"ctx-2","ceiling_reached":true}"""
    }
    val card = Suggestion("s1", Tone.FRIENDLY, "Merhaba")
    val refined = source(server).refine("ctx-1", card, "Merhaba!", RefineAction.MORE_FRIENDLY) as RefineOutcome.Success
    assertEquals(Tone.FRIENDLY, refined.suggestion.tone)
    assertEquals("ctx-2", refined.contextToken)
    assertTrue(refined.ceilingReached)
    assertEquals("more_friendly", JSONObject(String(server.lastPlaintext)).getString("action"))
  }

  @Test
  fun `profil ekran ekle sayaci ve kilit`() = runBlocking {
    val progress = FakeServer { _, _ ->
      200 to """{"status":"ok","screens":2,"notes_added":3,"max_screens":5,"cost":2,"profile_token":"pt","expires_in":900}"""
    }
    val outcome = source(progress).addProfileScreen(CapturedImage(byteArrayOf(1), 1, 1), null, "tr")
    assertEquals(ProfileScreenOutcome.Progress("pt", 2, 2, 5, counted = true, full = false), outcome)
    assertTrue(header(progress.lastPlaintext).isNull("profile_token"))

    val locked = FakeServer { _, _ -> 200 to """{"status":"minor_suspected","screens":1,"notes_added":0,"max_screens":5}""" }
    assertEquals(ProfileScreenOutcome.Locked, source(locked).addProfileScreen(CapturedImage(byteArrayOf(1), 1, 1), "pt", "tr"))
  }

  private companion object {
    const val BASE = "https://api.test"
  }
}
