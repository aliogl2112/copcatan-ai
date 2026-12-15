namespace Copcatan.Suggestions.Application.Prompting;

/// <summary>Yapılandırılmış çıktı şemaları (§4.2). Sunucu ayrıca kendi doğrulamasını yapar; şemaya güvenilmez.</summary>
public static class OutputSchemas
{
    private const string Safety = """
        {"type":"object","additionalProperties":false,
         "required":["minor_suspected","explicit_or_harmful","sensitive_unrelated_screen"],
         "properties":{"minor_suspected":{"type":"boolean"},"explicit_or_harmful":{"type":"boolean"},"sensitive_unrelated_screen":{"type":"boolean"}}}
        """;

    public static readonly string Analyze = """
        {"type":"object","additionalProperties":false,
         "required":["detected_mode","platform_guess","language","other_party_age_band","conversation_stage","other_party_signal",
                     "user_last_message_has_laugh_or_emoji","safety","ceiling_note","context_summary","exit_advice","suggestions",
                     "turns","speaker_confidence","reply_target","goal_applied"],
         "properties":{
           "detected_mode":{"type":"string","enum":["image","chat","unsupported"]},
           "platform_guess":{"type":"string"},
           "language":{"type":"string","enum":["tr","en"]},
           "other_party_age_band":{"type":"string","enum":["18-24","25-34","35-44","45+","unknown","minor_suspected"]},
           "conversation_stage":{"type":"string","enum":["icebreaker","warming_up","flowing","cooling","planning","none"]},
           "other_party_signal":{"type":"string","enum":["engaged","neutral","disinterested","uncomfortable","boundary","unknown"]},
           "user_last_message_has_laugh_or_emoji":{"type":"boolean"},
           "safety":SAFETY,
           "ceiling_note":{"type":"boolean"},
           "context_summary":{"type":"string"},
           "exit_advice":{"type":"string"},
           "suggestions":{"type":"array","items":{"type":"object","additionalProperties":false,"required":["tone","text"],
             "properties":{"tone":{"type":"string","enum":["mesafeli","curetkar","flortoz","arkadasca"]},"text":{"type":"string"}}}},
           "turns":{"type":"array","items":{"type":"object","additionalProperties":false,"required":["speaker","text_short"],
             "properties":{"speaker":{"type":"string","enum":["user","other","unknown"]},"text_short":{"type":"string"}}}},
           "speaker_confidence":{"type":"string","enum":["high","low"]},
           "reply_target":{"type":"string","enum":["last_other_turn","selected_message","none"]},
           "goal_applied":{"type":"boolean"}
         }}
        """.Replace("SAFETY", Safety, StringComparison.Ordinal);

    /// <summary>Profil ekranı not çıkarımı (ADR-039, ucuz model).</summary>
    public static readonly string ProfileNotes = """
        {"type":"object","additionalProperties":false,
         "required":["detected_mode","minor_suspected","sensitive_unrelated_screen","other_party_age_band","notes"],
         "properties":{
           "detected_mode":{"type":"string","enum":["profile","unsupported"]},
           "minor_suspected":{"type":"boolean"},
           "sensitive_unrelated_screen":{"type":"boolean"},
           "other_party_age_band":{"type":"string","enum":["18-24","25-34","35-44","45+","unknown","minor_suspected"]},
           "notes":{"type":"array","items":{"type":"object","additionalProperties":false,"required":["source","kind","note"],
             "properties":{"source":{"type":"string","enum":["bio","own_post","highlight","repost"]},
               "kind":{"type":"string","enum":["interest","humor_style","place","pet","activity","sensitive","irrelevant"]},
               "note":{"type":"string"}}}}
         }}
        """;

    /// <summary>Notlardan ilk DM üretimi (§4.10); ana model, görüntü yok.</summary>
    public static readonly string ProfileGenerate = """
        {"type":"object","additionalProperties":false,
         "required":["language","safety","ceiling_note","low_personal_content","context_summary","suggestions"],
         "properties":{
           "language":{"type":"string","enum":["tr","en"]},
           "safety":SAFETY,
           "ceiling_note":{"type":"boolean"},
           "low_personal_content":{"type":"boolean"},
           "context_summary":{"type":"string"},
           "suggestions":{"type":"array","items":{"type":"object","additionalProperties":false,"required":["tone","text"],
             "properties":{"tone":{"type":"string","enum":["arkadasca","flortoz","curetkar"]},"text":{"type":"string"}}}}
         }}
        """.Replace("SAFETY", Safety, StringComparison.Ordinal);

    public static readonly string Refine = """
        {"type":"object","additionalProperties":false,"required":["text","safety","ceiling_note"],
         "properties":{"text":{"type":"string"},"safety":SAFETY,"ceiling_note":{"type":"boolean"}}}
        """.Replace("SAFETY", Safety, StringComparison.Ordinal);
}
