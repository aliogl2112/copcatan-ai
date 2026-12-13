using System.Text;
using System.Text.Json;
using Copcatan.Suggestions.Application.Llm;
using Copcatan.Suggestions.Infrastructure.Ai;

namespace Copcatan.IntegrationTests;

/// <summary>
/// Sahte LLM: gerçek sağlayıcıya çağrı yok. Davranış görsel baytlarındaki işaretle seçilir (paralel testler birbirini
/// etkilemesin): <c>MODE=down</c> geçici hata, <c>MODE=minor</c> reşit olmayan izlenimi, <c>MODE=chat</c> düşük konuşan güvenli sohbet. Diğer her şey geçerli çıktı.
/// </summary>
public sealed class FakeModelClient : ILlmModelClient
{
    private static readonly string[] Openers = ["peki", "aslında", "şimdi", "bak", "tamam", "dur", "hmm", "valla", "yani", "hadi"];
    private int _calls;

    public Task<LlmResponse> InvokeAsync(string model, LlmRequest request, CancellationToken cancellationToken)
    {
        var n = Interlocked.Increment(ref _calls);
        var image = request.Image is { } bytes ? Encoding.ASCII.GetString(bytes.Span) : string.Empty;
        if (image.Contains("MODE=down", StringComparison.Ordinal))
        {
            throw new LlmTransientException("sahte kesinti");
        }

        var opener = Openers[n % Openers.Length];
        var chat = image.Contains("MODE=chat", StringComparison.Ordinal) || request.UserText.Contains("corrected who sent", StringComparison.Ordinal);
        var selected = request.UserText.Contains("target: selected", StringComparison.Ordinal);
        if (request.Purpose == "profile_notes")
        {
            var minor = image.Contains("MODE=minor", StringComparison.Ordinal);
            var notes = new { detected_mode = image.Contains("MODE=blank", StringComparison.Ordinal) ? "unsupported" : "profile", minor_suspected = minor,
                sensitive_unrelated_screen = false, other_party_age_band = "25-34",
                notes = new object[] { new { source = "own_post", kind = "activity", note = "kaya tırmanışı " + n }, new { source = "repost", kind = "sensitive", note = "sensitive" } } };
            return Task.FromResult(new LlmResponse(LlmStopKind.Completed, JsonSerializer.Serialize(notes), model));
        }

        if (request.Purpose == "profile_generate")
        {
            var generated = new
            {
                language = "tr", safety = Safety(false), ceiling_note = false, low_personal_content = false,
                context_summary = "Kaya tırmanışı yapıyor.",
                suggestions = new object[]
                {
                    new { tone = "arkadasca", text = $"{opener} tırmanışa yeni mi başladın?" },
                    new { tone = "curetkar", text = $"{Openers[(n + 3) % Openers.Length]} bence duvarda benden hızlısın ama bunu kanıtlaman lazım" },
                    new { tone = "flortoz", text = $"{Openers[(n + 6) % Openers.Length]} bir gün beraber tırmanırsak ipi gözüm kapalı sana emanet ederim, ama inişte kahveler senden" },
                },
            };
            return Task.FromResult(new LlmResponse(LlmStopKind.Completed, JsonSerializer.Serialize(generated), model));
        }

        object output = request.Purpose == "refine"
            ? new { text = $"{opener} o zaman kahveyi ben ısmarlarım, manzarayı sen anlatırsın", safety = Safety(false), ceiling_note = false }
            : new
            {
                detected_mode = chat ? "chat" : "image",
                platform_guess = "instagram",
                language = "tr",
                other_party_age_band = image.Contains("MODE=minor", StringComparison.Ordinal) ? "minor_suspected" : "25-34",
                conversation_stage = "none",
                other_party_signal = "engaged",
                user_last_message_has_laugh_or_emoji = false,
                safety = Safety(image.Contains("MODE=minor", StringComparison.Ordinal)),
                ceiling_note = false,
                context_summary = "Dağ zirvesi, sırt çantası, bulut denizi.",
                exit_advice = string.Empty,
                turns = chat
                    ? new object[] { new { speaker = "other", text_short = "hafta sonu kamp yaptım" }, new { speaker = "unknown", text_short = "sen hiç kamp yaptın mı" } }
                    : Array.Empty<object>(),
                speaker_confidence = chat && !request.UserText.Contains("corrected who sent", StringComparison.Ordinal) ? "low" : "high",
                reply_target = !chat ? "none" : selected ? "selected_message" : "last_other_turn",
                goal_applied = false,
                suggestions = new object[]
                {
                    new { tone = "arkadasca", text = $"{opener} bu dağ hangisi, rota zor muydu?" },
                    new { tone = "curetkar", text = $"{Openers[(n + 3) % Openers.Length]} bence asıl rehber sensin, haritayı da sen çizmişsindir kesin" },
                    new { tone = "flortoz", text = $"{Openers[(n + 6) % Openers.Length]} zirvede bir kahve molası verirsek manzarayı bana sen anlatırsın diye umuyorum" },
                },
            };
        return Task.FromResult(new LlmResponse(LlmStopKind.Completed, JsonSerializer.Serialize(output), model));
    }

    private static object Safety(bool minor) => new { minor_suspected = minor, explicit_or_harmful = false, sensitive_unrelated_screen = false };
}
