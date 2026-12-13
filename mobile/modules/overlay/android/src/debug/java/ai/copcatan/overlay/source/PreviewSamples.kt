package ai.copcatan.overlay.source

/**
 * YALNIZCA debug önizleme örnek metinleri (ADR-061). Havuz anahtarı `havuz/ton`: image, chat, revive (sıkıcı sohbeti
 * canlandırma), followup (son mesaj kullanıcınınsa ikinci mesaj), profile, soft ("Daha mesafeli": ton korunur, yumuşar),
 * strong (kendi tonunu güçlendirme). Yazım gündelik: sonda nokta yok, şapkalı harf yok.
 */
internal object PreviewSamples {
  val TR: Map<String, List<String>> = mapOf(
    "image/friendly" to listOf(
      "bu fotoğraf iyi bi hafta sonu hikayesine benziyor, anlatsana",
      "orası neresi ya, ben de gitmek istedim şimdi",
      "ışık çok güzel düşmüş, kendin mi çektin?",
    ),
    "image/flirty" to listOf(
      "bu manzara güzel ama kadrajdaki gülümseme daha çok dikkatimi çekti",
      "bi dahaki gün batımında rehberlik teklifim geçerli",
      "böyle bi yeri tek başına keşfetmek olmaz, yanında yer var mı",
    ),
    "image/bold" to listOf(
      "itiraf et, o fotoğraf için en az on deneme yaptın",
      "bahse girerim oraya ilk giden sen değilsin ama en iyi pozu sen vermişsin",
      "bu kadar iyi çıkman haksızlık, sırrını söyle",
    ),
    "chat/friendly" to listOf(
      "ciddi misin ya, sonra ne oldu?",
      "bunu ben de hep merak etmişimdir, sen nasıl başladın?",
      "haklısın bence de, peki sen olsan ne yapardın?",
    ),
    "chat/flirty" to listOf(
      "bunu yüz yüze anlatsan daha eğlenceli olurdu bence",
      "seninle bu konuyu konuşmak bayağı keyifli, devam et",
      "böyle anlatınca insan dinlemek istiyor, bi kahvede devam mı",
    ),
    "chat/bold" to listOf(
      "bence bunu tam anlatmıyorsun, asıl olay başka",
      "tamam ikna oldum ama bi şartım var, ilk ben seçerim",
      "iddiaya girerim bunu ilk kez bana anlatıyorsun",
    ),
    "revive/friendly" to listOf(
      "madem ikimiz de yatıyoruz, bugünün en saçma anını anlat bakalım",
      "hadi bi oyun: bu hafta seni en çok güldüren şey neydi?",
      "sıkıcı bi gün gibi, en azından akşama güzel bi plan var mı",
    ),
    "revive/flirty" to listOf(
      "yatma yarışında berabere kaldık, rövanşı bi kahvede yapsak mı",
      "bu sohbet de uykuya dalmak üzere, bi tek sen uyandırabilirsin",
      "şu an tavana bakmak yerine bi şey anlatsan bence daha iyi olur",
    ),
    "revive/bold" to listOf(
      "bu sohbet de bizim gibi yatıyor, kalk biraz: en son neye kahkahayla güldün?",
      "tamam bu konuşma resmen uyudu, şimdi bana ilginç bi şey söyle bakalım",
      "naber napıyosun turunu geçtik, şimdi asıl soru: hafta sonu ne yapıyoruz",
    ),
    "followup/friendly" to listOf(
      "bu arada bi şey sormayı unuttum, sen o işi bitirebildin mi?",
      "bi de şunu söylemeden geçmeyeyim, önerin gerçekten iyiydi",
      "ha bu arada, hafta sonu planın netleşti mi",
    ),
    "followup/flirty" to listOf(
      "cevabını beklerken aklıma bi şey geldi, sonra anlatırım ama merak et",
      "bu arada mesajına gülümsemeden edemedim",
      "dur bi şey ekleyeyim, seninle konuşmak iyi geliyor",
    ),
    "followup/bold" to listOf(
      "cevap gecikiyor, demek ki iyi bi şey düşünüyorsun",
      "tamam ben bi daha yazıyorum ama bu sefer sıra sende",
      "sessizliği onay olarak alıyorum, plan kesinleşti o zaman",
    ),
    "profile/friendly" to listOf(
      "tırmanışa ne zaman başladın, salonda mı kayada mı daha rahatsın?",
      "kahveyi filtre mi seversin yoksa demlik mi, önemli soru",
      "o konser fotoğrafı bayağı iyi, kimdi sahnedeki?",
    ),
    "profile/flirty" to listOf(
      "bi gün beraber tırmanırsak ipi sana emanet ederim, kahveler benden",
      "kedin onay verirse bi kahveye ne dersin",
      "profilini görünce yazmadan duramadım, bu kadar güzel bi zevk olmaz",
    ),
    "profile/bold" to listOf(
      "bence duvarda benden hızlısın ama bunu bi gün kanıtlaman lazım",
      "en iyi kahveciyi bildiğimi iddia ediyorum, itiraz eden kaybeder",
      "müzik zevkin iyi ama benim listem daha iyi, iddiaya var mısın",
    ),
    "soft/friendly" to listOf("anladım, kendine iyi bak bu arada", "tamamdır, sonra devam ederiz istersen"),
    "soft/flirty" to listOf(
      "seninle konuşmak gerçekten keyifli, acelesi yok",
      "belki bi gün bi kahvede devam ederiz, ne dersin",
    ),
    "soft/bold" to listOf(
      "biraz iddialıyım ama haklı çıkabilirim, ne dersin",
      "bence bunu ben kazanırım ama sana da şans tanırım",
    ),
    "strong/friendly" to listOf(
      "ya bayıldım buna, sen çok iyi birisin gerçekten",
      "hadi anlat her şeyi, şimdi çok merak ettim",
    ),
    "strong/flirty" to listOf(
      "dürüst olayım, mesajların gününü güzelleştiriyor",
      "bu sohbeti yüz yüze sürdürmek için iyi bi bahane arıyorum",
    ),
    "strong/bold" to listOf(
      "tamam karar verdim, cumartesi kahveler senden",
      "meydan okuyorum, bu hafta sonu kim daha iyi plan yapacak görelim",
    ),
  )

  val EN: Map<String, List<String>> = mapOf(
    "image/friendly" to listOf(
      "this looks like a good weekend story, tell me",
      "where is that place, now i want to go too",
      "the light in this one is great, did you take it?",
    ),
    "image/flirty" to listOf(
      "the view is nice but the smile in the frame caught my eye more",
      "my offer to be your sunset guide next time still stands",
      "a place like that shouldn't be explored alone, room for one more?",
    ),
    "image/bold" to listOf(
      "be honest, that photo took at least ten tries",
      "bet you weren't the first one there but you got the best shot",
      "looking this good in a photo should be illegal, what's the secret",
    ),
    "chat/friendly" to listOf(
      "wait really, then what happened?",
      "i always wondered about that, how did you start?",
      "fair point honestly, what would you do?",
    ),
    "chat/flirty" to listOf(
      "this would be more fun to hear in person",
      "talking to you about this is kinda the best part of my day",
      "the way you tell it makes me want more, coffee sometime?",
    ),
    "chat/bold" to listOf(
      "pretty sure you're not telling me the whole story",
      "okay i'm convinced, but i pick first",
      "bet you've never told anyone this before",
    ),
    "revive/friendly" to listOf(
      "since we're both horizontal, what's the weirdest thing that happened today?",
      "quick game: what made you laugh the most this week?",
      "sounds like a slow day, any good plans for tonight at least?",
    ),
    "revive/flirty" to listOf(
      "looks like a tie in the lying around contest, rematch over coffee?",
      "this chat is falling asleep, only you can wake it up",
      "staring at the ceiling is overrated, tell me something instead",
    ),
    "revive/bold" to listOf(
      "this chat is as lazy as we are, quick question: what made you laugh out loud last?",
      "okay this convo officially fell asleep, say something interesting",
      "we did the wyd part, now the real question: what are we doing this weekend",
    ),
    "followup/friendly" to listOf(
      "oh and i forgot to ask, did you finish that thing?",
      "also, your recommendation was really good",
      "btw did your weekend plans work out",
    ),
    "followup/flirty" to listOf(
      "while waiting for your reply something came to mind, i'll tell you later",
      "couldn't help smiling at your message btw",
      "one more thing, talking to you is nice",
    ),
    "followup/bold" to listOf(
      "slow reply means you're thinking of something good",
      "okay i'm texting again but next one's on you",
      "taking the silence as a yes, plan's on then",
    ),
    "profile/friendly" to listOf(
      "how long have you been climbing, gym or real rock?",
      "filter coffee or espresso, important question",
      "that concert photo is great, who was on stage?",
    ),
    "profile/flirty" to listOf(
      "if we ever climb together i'll trust you with the rope, coffee's on me",
      "if your cat approves, how about a coffee",
      "had to write after seeing your profile, taste this good is rare",
    ),
    "profile/bold" to listOf(
      "i bet you're faster on the wall than me, prove it someday",
      "i claim i know the best coffee spot in town, fight me",
      "your music taste is good but my playlist is better, wanna bet",
    ),
    "soft/friendly" to listOf("got it, take care btw", "all good, we can pick this up later"),
    "soft/flirty" to listOf("talking to you is really nice, no rush", "maybe we continue this over coffee one day"),
    "soft/bold" to listOf("bit of a bold claim but i might be right", "i think i'd win this but i'll give you a chance"),
    "strong/friendly" to listOf("love this, you're honestly great", "tell me everything, i'm so curious now"),
    "strong/flirty" to listOf("honestly your messages make my day", "looking for a good excuse to continue this in person"),
    "strong/bold" to listOf("okay decided, coffee's on you saturday", "challenge: let's see who plans the better weekend"),
  )
}
