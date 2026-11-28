import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { View } from 'react-native';
import { useTranslation } from 'react-i18next';

import { useSession } from '../auth/session';
import { AppText } from '../components/AppText';
import { Button } from '../components/Button';
import { useTheme } from '../theme/ThemeProvider';

/**
 * Uygulama içi hesap silme (§8, Play hesap silme şartı, ADR-047, ADR-051). İki adımlı onay; talep sunucuya
 * ulaşınca oturum kapanır ve giriş ekranına dönülür.
 */
export function DeleteAccountSection() {
  const { t } = useTranslation();
  const theme = useTheme();
  const queryClient = useQueryClient();
  const deleteAccount = useSession((s) => s.deleteAccount);
  const [confirming, setConfirming] = useState(false);
  const [pending, setPending] = useState(false);
  const [failed, setFailed] = useState(false);

  const onDelete = async () => {
    setPending(true);
    setFailed(false);
    try {
      await deleteAccount();
      queryClient.clear();
    } catch {
      setFailed(true);
      setPending(false);
    }
  };

  return (
    <View testID="privacy-delete" style={{ gap: theme.spacing.sm }}>
      <AppText variant="heading" accessibilityRole="header">
        {t('privacy.deleteTitle')}
      </AppText>
      <AppText tone="muted">{t('privacy.deleteBody')}</AppText>
      {confirming ? (
        <View style={{ gap: theme.spacing.xs }}>
          <AppText tone="danger">{t('privacy.deleteConfirm')}</AppText>
          <Button
            testID="privacy-delete-confirm"
            variant="secondary"
            label={t('privacy.deleteYes')}
            pending={pending}
            onPress={() => void onDelete()}
          />
          <Button
            testID="privacy-delete-cancel"
            variant="ghost"
            label={t('privacy.deleteCancel')}
            disabled={pending}
            onPress={() => {
              setConfirming(false);
              setFailed(false);
            }}
          />
        </View>
      ) : (
        <Button
          testID="privacy-delete-start"
          variant="secondary"
          label={t('privacy.delete')}
          onPress={() => setConfirming(true)}
        />
      )}
      {failed ? (
        <AppText testID="privacy-delete-failed" tone="danger" accessibilityLiveRegion="polite">
          {t('privacy.deleteFailed')}
        </AppText>
      ) : null}
    </View>
  );
}
