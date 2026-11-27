import { act, fireEvent, screen } from '@testing-library/react-native';
import { useState } from 'react';
import { Pressable, Text } from 'react-native';
import { useTranslation } from 'react-i18next';

import { Button } from '../src/components/Button';
import { ErrorView } from '../src/components/ErrorView';
import { Skeleton, SkeletonRegion } from '../src/components/Skeleton';
import { changeLanguage, detectDeviceLanguage, initialLanguage } from '../src/i18n';
import { kv, prefKeys } from '../src/storage/kv';
import { renderWithProviders } from './helpers/render';

beforeEach(async () => {
  await act(() => changeLanguage('tr'));
});

describe('Skeleton (§10)', () => {
  beforeEach(() => jest.useFakeTimers());
  afterEach(() => jest.useRealTimers());

  it('150 ms içinde görünmez, aynı boyutta yer tutar', async () => {
    await renderWithProviders(<Skeleton height={24} width={120} />);
    expect(screen.getByTestId('skeleton-placeholder')).toHaveStyle({ height: 24, width: 120 });
    expect(screen.queryByTestId('skeleton')).toBeNull();
    await act(() => jest.advanceTimersByTime(149));
    expect(screen.queryByTestId('skeleton')).toBeNull();
    await act(() => jest.advanceTimersByTime(1));
    expect(screen.getByTestId('skeleton')).toHaveStyle({ height: 24, width: 120 });
  });

  it('bölge TalkBack için "Yükleniyor" ve meşgul olarak duyurulur', async () => {
    await renderWithProviders(
      <SkeletonRegion>
        <Skeleton height={10} />
      </SkeletonRegion>,
    );
    const region = screen.getByTestId('skeleton-region');
    expect(region.props.accessibilityLabel).toBe('Yükleniyor');
    expect(region.props.accessibilityState).toEqual({ busy: true });
  });
});

describe('Button', () => {
  it('bekleyen düğme spinner almaz: pasif ve "Hazırlanıyor…"', async () => {
    const onPress = jest.fn();
    await renderWithProviders(<Button testID="b" label="Gönder" pending onPress={onPress} />);
    expect(screen.getByText('Hazırlanıyor…')).toBeTruthy();
    expect(screen.queryByText('Gönder')).toBeNull();
    await fireEvent.press(screen.getByTestId('b'));
    expect(onPress).not.toHaveBeenCalled();
    expect(screen.getByTestId('b')).toBeDisabled();
  });

  it('hata görünümü "Tekrar dene" ile yeniden dener', async () => {
    const onRetry = jest.fn();
    await renderWithProviders(<ErrorView onRetry={onRetry} />);
    await fireEvent.press(screen.getByText('Tekrar dene'));
    expect(onRetry).toHaveBeenCalledTimes(1);
  });
});

/** Dil değişince bileşen yeniden bağlanmaz (durum korunur) ve ağ isteği yapılmaz (§13). */
function LanguageProbe() {
  const { t } = useTranslation();
  const [count, setCount] = useState(0);
  return (
    <>
      <Text testID="label">{t('settings.title')}</Text>
      <Text testID="count">{count}</Text>
      <Pressable testID="inc" onPress={() => setCount((c) => c + 1)} />
    </>
  );
}

describe('dil değişimi (§10, §13)', () => {
  it('anında yeniden çizer, durumu korur, ağ isteği yapmaz, seçimi MMKV’ye yazar', async () => {
    const fetchSpy = jest.fn();
    global.fetch = fetchSpy as unknown as typeof fetch;
    await renderWithProviders(<LanguageProbe />);
    await fireEvent.press(screen.getByTestId('inc'));
    await fireEvent.press(screen.getByTestId('inc'));
    expect(screen.getByTestId('label')).toHaveTextContent('Ayarlar');

    await act(() => changeLanguage('en'));

    expect(screen.getByTestId('label')).toHaveTextContent('Settings');
    expect(screen.getByTestId('count')).toHaveTextContent('2');
    expect(fetchSpy).not.toHaveBeenCalled();
    expect(kv.getString(prefKeys.language)).toBe('en');
    expect(initialLanguage()).toBe('en');
  });

  it('cihaz dili tr ise Türkçe, değilse İngilizce', async () => {
    const localization = jest.requireMock<{ getLocales: jest.Mock }>('expo-localization');
    localization.getLocales.mockReturnValueOnce([{ languageCode: 'tr' }]);
    expect(detectDeviceLanguage()).toBe('tr');
    localization.getLocales.mockReturnValueOnce([{ languageCode: 'de' }]);
    expect(detectDeviceLanguage()).toBe('en');
  });
});
