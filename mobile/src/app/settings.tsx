import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { Linking } from 'react-native';
import { useTranslation } from 'react-i18next';

import { useSession } from '../auth/session';
import { fetchSubscriptionStatus, subscriptionQueryKey } from '../billing/billingApi';
import { manageSubscriptionUrl } from '../billing/plans';
import { restoreAll, type RestoreOutcome } from '../billing/purchase';
import { AppText } from '../components/AppText';
import { Button } from '../components/Button';
import { Checkbox } from '../components/Checkbox';
import { Screen } from '../components/Screen';
import { SegmentedControl } from '../components/SegmentedControl';
import { changeLanguage, isLanguage, type Language } from '../i18n';
import {
  markPreferencesDirty,
  readDetectMessageLanguage,
  syncPreferences,
  writeDetectMessageLanguage,
} from '../preferences/preferences';
import { useThemeContext, type ThemePreference } from '../theme/ThemeProvider';

const RESTORE_MESSAGE = {
  restored: 'paywall.restored',
  nothing: 'paywall.nothing',
  unavailable: 'paywall.unavailable',
  network: 'paywall.network',
  failed: 'paywall.failed',
} as const satisfies Record<RestoreOutcome, string>;

/**
 * Ayarlar: dil ve tema anında uygulanır, yeniden başlatma ve ağ isteği yok (§10, §13). Değişen tercihler
 * ekrandan çıkınca sunucuya yazılır (`PATCH /v1/me/preferences`, ADR-030).
 */
export default function SettingsScreen() {
  const { t, i18n } = useTranslation();
  const { preference, setPreference } = useThemeContext();
  const signOut = useSession((s) => s.signOut);
  const queryClient = useQueryClient();
  const [pending, setPending] = useState(false);
  const [detectLanguage, setDetectLanguage] = useState(readDetectMessageLanguage);
  // Abonelik durumu yalnızca düğmeye basınca okunur (önbellekte varsa ağ yok): Ayarlar açılışı istek yapmaz.
  const loadSubscription = () =>
    queryClient.fetchQuery({
      queryKey: subscriptionQueryKey,
      queryFn: fetchSubscriptionStatus,
      staleTime: 30_000,
    });
  const [restoring, setRestoring] = useState(false);
  const [restoreResult, setRestoreResult] = useState<RestoreOutcome | null>(null);

  useEffect(() => () => void syncPreferences(), []);
  const language: Language = isLanguage(i18n.language) ? i18n.language : 'en';

  const onManage = async () => {
    const status = await loadSubscription().catch(() => undefined);
    await Linking.openURL(manageSubscriptionUrl(status?.productId, status?.packageName));
  };

  const onRestore = async () => {
    setRestoring(true);
    try {
      const outcome = await restoreAll((await loadSubscription()).productId);
      if (outcome === 'restored')
        await queryClient.invalidateQueries({ queryKey: subscriptionQueryKey });
      setRestoreResult(outcome);
    } catch {
      setRestoreResult('network');
    } finally {
      setRestoring(false);
    }
  };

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
      back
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
        onChange={(next) => {
          markPreferencesDirty();
          void changeLanguage(next);
        }}
        options={[
          { value: 'tr', label: t('settings.languageTr') },
          { value: 'en', label: t('settings.languageEn') },
        ]}
      />
      <AppText variant="heading">{t('settings.theme')}</AppText>
      <SegmentedControl<ThemePreference>
        testID="theme"
        value={preference}
        onChange={(next) => {
          markPreferencesDirty();
          setPreference(next);
        }}
        options={[
          { value: 'system', label: t('settings.themeSystem') },
          { value: 'light', label: t('settings.themeLight') },
          { value: 'dark', label: t('settings.themeDark') },
        ]}
      />
      <AppText variant="heading">{t('subscription.title')}</AppText>
      <Button
        testID="settings-manage-subscription"
        variant="secondary"
        label={t('paywall.manage')}
        onPress={() => void onManage()}
      />
      <Button
        testID="settings-restore"
        variant="ghost"
        label={t('paywall.restore')}
        pending={restoring}
        onPress={() => void onRestore()}
      />
      {restoreResult ? (
        <AppText
          testID="settings-restore-result"
          tone={restoreResult === 'restored' ? 'default' : 'danger'}
          accessibilityLiveRegion="polite"
        >
          {t(RESTORE_MESSAGE[restoreResult])}
        </AppText>
      ) : null}
      <Checkbox
        testID="detect-message-language"
        label={t('settings.detectMessageLanguage')}
        checked={detectLanguage}
        onChange={(next) => {
          writeDetectMessageLanguage(next);
          setDetectLanguage(next);
        }}
      />
    </Screen>
  );
}
