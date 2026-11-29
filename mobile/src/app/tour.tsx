import { router, useLocalSearchParams } from 'expo-router';
import { useCallback, useEffect, useRef, useState, type ComponentRef } from 'react';
import { AccessibilityInfo, BackHandler, View, Text } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { useTranslation } from 'react-i18next';

import { AppText } from '../components/AppText';
import { Button } from '../components/Button';
import { useTheme } from '../theme/ThemeProvider';
import { MockScene } from '../tour/MockScenes';
import { Spotlight } from '../tour/Spotlight';
import { TOUR_STEPS } from '../tour/steps';
import { completeTour } from '../tour/tourState';

/**
 * İlk açılış öğreticisi (§9): girişten sonra bir kez otomatik açılır, Ayarlar'dan tekrar izlenebilir
 * (`/tour?replay=1`). Bitir veya Atla `tourCompleted` yazar. Overlay kısmı gerçek izin istemeden örnek panelle
 * anlatılır. Metinler dil dosyalarından; dil değişirse açık tur anında güncellenir.
 */
export default function TourScreen() {
  const { t } = useTranslation();
  const theme = useTheme();
  const { replay } = useLocalSearchParams<{ replay?: string }>();
  const [index, setIndex] = useState(0);
  const titleRef = useRef<ComponentRef<typeof Text>>(null);
  const step = TOUR_STEPS[index] ?? TOUR_STEPS[0];
  const total = TOUR_STEPS.length;
  const last = index === total - 1;

  const close = useCallback(() => {
    completeTour();
    if (replay && router.canGoBack()) {
      router.back();
    } else {
      router.replace('/');
    }
  }, [replay]);

  const back = useCallback(() => setIndex((i) => Math.max(0, i - 1)), []);
  const next = useCallback(() => {
    if (last) close();
    else setIndex((i) => i + 1);
  }, [last, close]);

  useEffect(() => {
    // Donanım geri tuşu bir önceki adıma döner; ilk adımda turu kapatmaz (Atla görünür kalır).
    const sub = BackHandler.addEventListener('hardwareBackPress', () => {
      if (index > 0) back();
      return true;
    });
    return () => sub.remove();
  }, [index, back]);

  useEffect(() => {
    // TalkBack: adım değişince odak balon başlığına taşınır.
    const node = titleRef.current;
    if (node) AccessibilityInfo.sendAccessibilityEvent?.(node, 'focus');
  }, [index]);

  const counter = { current: index + 1, total };

  return (
    <SafeAreaView
      style={{ flex: 1, backgroundColor: theme.colors.background }}
      edges={['top', 'bottom', 'left', 'right']}
    >
      <Spotlight
        target={'target' in step ? step.target : undefined}
        scene={<MockScene key={step.scene} scene={step.scene} />}
        renderBalloon={() => (
          <View
            testID="tour-balloon"
            accessibilityViewIsModal
            accessibilityLabel={t('tour.regionLabel')}
            style={{
              margin: theme.spacing.md,
              padding: theme.spacing.md,
              gap: theme.spacing.sm,
              borderRadius: theme.radius.lg,
              backgroundColor: theme.colors.surface,
              borderWidth: 1,
              borderColor: theme.colors.border,
            }}
          >
            <View
              style={{
                flexDirection: 'row',
                justifyContent: 'space-between',
                alignItems: 'center',
              }}
            >
              <AppText
                testID="tour-counter"
                variant="caption"
                tone="muted"
                accessibilityLabel={t('tour.counterLabel', counter)}
              >
                {t('tour.counter', counter)}
              </AppText>
              {last ? null : (
                <Button testID="tour-skip" variant="ghost" label={t('tour.skip')} onPress={close} />
              )}
            </View>
            <AppText
              ref={titleRef}
              testID="tour-title"
              variant="heading"
              accessibilityRole="header"
              accessibilityLiveRegion="polite"
            >
              {t(step.title)}
            </AppText>
            <AppText testID="tour-body">{t(step.body)}</AppText>
            <View style={{ flexDirection: 'row', gap: theme.spacing.sm }}>
              {index > 0 ? (
                <View style={{ flex: 1 }}>
                  <Button
                    testID="tour-back"
                    variant="secondary"
                    label={t('tour.back')}
                    onPress={back}
                  />
                </View>
              ) : null}
              <View style={{ flex: 1 }}>
                <Button
                  testID={last ? 'tour-finish' : 'tour-next'}
                  label={last ? t('tour.finish') : t('tour.next')}
                  onPress={next}
                />
              </View>
            </View>
          </View>
        )}
      />
    </SafeAreaView>
  );
}
