import { router } from 'expo-router';
import { View } from 'react-native';
import { useTranslation } from 'react-i18next';

import { AppText } from '../components/AppText';
import { Button } from '../components/Button';
import { Screen } from '../components/Screen';
import { acceptCaptureConsent } from '../overlay/consent';
import { useOverlaySession } from '../overlay/overlaySession';
import { useTheme } from '../theme/ThemeProvider';

const SECTIONS = [
  ['consent.whatTitle', 'consent.whatBody'],
  ['consent.whereTitle', 'consent.whereBody'],
  ['consent.storeTitle', 'consent.storeBody'],
] as const;

/**
 * Tam ekran "prominent disclosure" (§3, §11): yakalama başlamadan önce neyin okunduğu, nereye gittiği ve
 * saklanmadığı anlatılır. Onay olmadan oturum başlamaz.
 */
export default function CaptureConsentScreen() {
  const { t } = useTranslation();
  const theme = useTheme();

  const onAccept = () => {
    void acceptCaptureConsent();
    router.back();
    void useOverlaySession.getState().start();
  };

  return (
    <Screen
      back
      footer={
        <>
          <Button testID="consent-accept" label={t('consent.accept')} onPress={onAccept} />
          <Button
            testID="consent-decline"
            variant="ghost"
            label={t('consent.decline')}
            onPress={() => router.back()}
          />
        </>
      }
    >
      <AppText variant="title" accessibilityRole="header">
        {t('consent.title')}
      </AppText>
      <AppText>{t('consent.intro')}</AppText>
      {SECTIONS.map(([title, body]) => (
        <View key={title} style={{ gap: theme.spacing.xs }}>
          <AppText variant="heading" accessibilityRole="header">
            {t(title)}
          </AppText>
          <AppText tone="muted">{t(body)}</AppText>
        </View>
      ))}
      <AppText tone="muted">{t('consent.indicator')}</AppText>
    </Screen>
  );
}
