/**
 * @jest-environment node
 */
import { ageOn, isAdult, validateBirthDate } from '../src/ageGate/age';

const now = new Date(2026, 10, 27); // 27 Kasım 2026, yerel

describe('yaş kapısı hesapları (§4.6)', () => {
  it('18. doğum günü bugün ise yetişkin', () => {
    expect(isAdult({ day: 27, month: 11, year: 2008 }, now)).toBe(true);
  });

  it('18. doğum günü yarın ise yetişkin değil', () => {
    expect(isAdult({ day: 28, month: 11, year: 2008 }, now)).toBe(false);
    expect(ageOn({ day: 28, month: 11, year: 2008 }, now)).toBe(17);
  });

  it('aynı ay, önceki gün ve önceki ay', () => {
    expect(ageOn({ day: 26, month: 11, year: 2000 }, now)).toBe(26);
    expect(ageOn({ day: 1, month: 12, year: 2000 }, now)).toBe(25);
  });

  it('29 Şubat doğumlu artık olmayan yılda 1 Mart’ta yaş alır', () => {
    const birth = { day: 29, month: 2, year: 2008 };
    expect(ageOn(birth, new Date(2026, 1, 28))).toBe(17);
    expect(ageOn(birth, new Date(2026, 2, 1))).toBe(18);
  });

  it.each([
    [{ day: 31, month: 2, year: 2000 }],
    [{ day: 0, month: 1, year: 2000 }],
    [{ day: 1, month: 13, year: 2000 }],
    [{ day: 1, month: 1, year: 1800 }],
    [{ day: Number.NaN, month: 1, year: 2000 }],
  ])('geçersiz tarih reddedilir: %o', (input) => {
    expect(validateBirthDate(input, now)).toBe('invalidDate');
  });

  it('gelecek tarih reddedilir, bugün kabul edilir', () => {
    expect(validateBirthDate({ day: 28, month: 11, year: 2026 }, now)).toBe('futureDate');
    expect(validateBirthDate({ day: 27, month: 11, year: 2026 }, now)).toBeNull();
  });
});
