import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';

import { useSession } from '../auth/session';
import { AppText } from '../components/AppText';
import { Button } from '../components/Button';
import { Screen } from '../components/Screen';
import { SegmentedControl } from '../components/SegmentedControl';
import { changeLanguage, isLanguage, type Language } from '../i18n';
import { useThemeContext, type ThemePreference } from '../theme/ThemeProvider';

/** Ayarlar iskeleti: dil ve tema anında uygulanır, yeniden başlatma ve ağ isteği yok (§10, §13). */
export default function SettingsScreen() {
  const { t, i18n } = useTranslation();
  const { preference, setPreference } = useThemeContext();
  const signOut = useSession((s) => s.signOut);
  const queryClient = useQueryClient();
  const [pending, setPending] = useState(false);
  const language: Language = isLanguage(i18n.language) ? i18n.language : 'en';

  const onSignOut = async () => {
    setPending(true);
    try {
      await signOut();
      queryClient.clear();
    } finally {
      setPending(false);
    }
  };

  return (
    <Screen
      footer={
        <Button
          testID="sign-out"
          variant="ghost"
          label={t('settings.signOut')}
          pending={pending}
          onPress={onSignOut}
        />
      }
    >
      <AppText variant="title" accessibilityRole="header">
        {t('settings.title')}
      </AppText>
      <AppText variant="heading">{t('settings.language')}</AppText>
      <SegmentedControl<Language>
        testID="language"
        value={language}
        onChange={(next) => void changeLanguage(next)}
        options={[
          { value: 'tr', label: t('settings.languageTr') },
          { value: 'en', label: t('settings.languageEn') },
        ]}
      />
      <AppText variant="heading">{t('settings.theme')}</AppText>
      <SegmentedControl<ThemePreference>
        testID="theme"
        value={preference}
        onChange={setPreference}
        options={[
          { value: 'system', label: t('settings.themeSystem') },
          { value: 'light', label: t('settings.themeLight') },
          { value: 'dark', label: t('settings.themeDark') },
        ]}
      />
    </Screen>
  );
}
