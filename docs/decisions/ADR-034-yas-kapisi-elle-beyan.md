# ADR-034: Yaş kapısı elle beyanla kalır
Tarih: 2026-11-27 | Durum: Kabul

**Bağlam:** Kullanıcı, doğum tarihi yerine Google hesabının yaşının kullanılmasını sordu. Google ID token yaş ya da doğum tarihi içermez. People API `user.birthday.read` hassas kapsamdır: Google doğrulaması ister ve kullanıcı doğum tarihini gizleyebilir. Play Age Signals her ülkede yoktur.
**Karar (kullanıcı onayı):** Yaş kapısı girişten önce elle doğum tarihi beyanıyla kalır (F4 akışı, 18 altı kilit). Karşı tarafın yaşı overlay panelinde otomatik ya da elle girilir; 18 altı istek oluşturmaz.
**Alternatif:** People API doğum tarihi (hassas kapsam, gizlenebilir); Play Age Signals (bölge sınırlı). İleride ek sinyal olarak eklenebilir; beyanın yerini almaz.
