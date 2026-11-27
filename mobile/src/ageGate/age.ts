/**
 * Yaş kapısı hesapları (§4.6). Doğum tarihi yalnızca bu hesap için bellekte kullanılır; diske, sunucuya,
 * loga gitmez. Sunucuya yalnızca 18+ beyanı (`adultConfirmed`) ve koşul sürümü gider.
 */
export const ADULT_AGE = 18;

export type BirthDate = { day: number; month: number; year: number };

export type BirthDateError = 'invalidDate' | 'futureDate';

const MIN_YEAR = 1900;

export function validateBirthDate(input: BirthDate, now: Date): BirthDateError | null {
  const { day, month, year } = input;
  if (![day, month, year].every(Number.isInteger) || year < MIN_YEAR || month < 1 || month > 12) {
    return 'invalidDate';
  }
  // Takvim kontrolü: 31 Şubat gibi tarihler Date'te taşar.
  const date = new Date(year, month - 1, day);
  if (date.getFullYear() !== year || date.getMonth() !== month - 1 || date.getDate() !== day) {
    return 'invalidDate';
  }
  const today = new Date(now.getFullYear(), now.getMonth(), now.getDate());
  if (date > today) {
    return 'futureDate';
  }
  return null;
}

/** Tam yıl olarak yaş; doğum günü bu yıl henüz gelmediyse bir eksik. Cihazın yerel takvimine göre. */
export function ageOn(input: BirthDate, now: Date): number {
  let age = now.getFullYear() - input.year;
  const month = now.getMonth() + 1;
  if (month < input.month || (month === input.month && now.getDate() < input.day)) {
    age -= 1;
  }
  return age;
}

export function isAdult(input: BirthDate, now: Date): boolean {
  return ageOn(input, now) >= ADULT_AGE;
}
