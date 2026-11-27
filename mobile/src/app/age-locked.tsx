import { useTranslation } from 'react-i18next';

import { AppText } from '../components/AppText';
import { Screen } from '../components/Screen';
import { Wordmark } from '../components/Wordmark';

/** 18 altı: kullanılamaz mesajı; geri dönüş ve tekrar deneme yok (§4.6). */
export default function AgeLockedScreen() {
  const { t } = useTranslation();
  return (
    <Screen>
      <Wordmark />
      <AppText variant="title" accessibilityRole="header" testID="age-locked-title">
        {t('ageLocked.title')}
      </AppText>
      <AppText tone="muted">{t('ageLocked.body')}</AppText>
    </Screen>
  );
}
