import { useQuery, useQueryClient } from '@tanstack/react-query';
import { router } from 'expo-router';
import { useState } from 'react';
import { View } from 'react-native';
import { useTranslation } from 'react-i18next';

import { AppText } from '../components/AppText';
import { Button } from '../components/Button';
import { ErrorView } from '../components/ErrorView';
import { Screen } from '../components/Screen';
import { Skeleton, SkeletonRegion } from '../components/Skeleton';
import { formatDate } from '../i18n';
import {
  CONSENT_TYPES,
  consentsQueryKey,
  fetchConsents,
  withdrawConsent,
  type ConsentType,
} from '../overlay/consent';
import { useOverlaySession } from '../overlay/overlaySession';
import { DeleteAccountSection } from '../privacy/DeleteAccountSection';
import { ExportSection } from '../privacy/ExportSection';
import { useTheme } from '../theme/ThemeProvider';

const CONSENT_TEXT = {
  screen_capture: ['privacy.screenCapture', 'privacy.screenCaptureBody'],
  ai_processing: ['privacy.aiProcessing', 'privacy.aiProcessingBody'],
  cross_border_transfer: ['privacy.crossBorder', 'privacy.crossBorderBody'],
} as const satisfies Record<ConsentType, readonly [string, string]>;

/**
 * Gizlilik ve verilerim (§8, ADR-048, ADR-050): rızaların durumu sunucudan okunur, her biri ayrı geri çekilir,
 * eksik rıza varsa Üret'in çalışmayacağı ve yeniden verme yolu gösterilir. Geri çekme öncesi onay istenir.
 * Veri dışa aktarma ve hesap silme de buradadır.
 */
export default function PrivacyScreen() {
  const { t, i18n } = useTranslation();
  const theme = useTheme();
  const queryClient = useQueryClient();
  const consents = useQuery({ queryKey: consentsQueryKey, queryFn: fetchConsents });
  const [confirming, setConfirming] = useState<ConsentType | null>(null);
  const [withdrawing, setWithdrawing] = useState(false);
  const [failed, setFailed] = useState(false);

  const onWithdraw = async (type: ConsentType) => {
    setWithdrawing(true);
    setFailed(false);
    try {
      await withdrawConsent(type);
      // Rıza eksikken baloncuk boşuna açık kalmaz; Üret sunucuda zaten 403 alır.
      if (useOverlaySession.getState().status !== 'inactive') useOverlaySession.getState().stop();
      setConfirming(null);
      await queryClient.invalidateQueries({ queryKey: consentsQueryKey });
    } catch {
      setFailed(true);
    } finally {
      setWithdrawing(false);
    }
  };

  const renderConsents = () => {
    if (consents.isPending) {
      return (
        <SkeletonRegion>
          <View style={{ gap: theme.spacing.sm }}>
            {CONSENT_TYPES.map((type) => (
              <Skeleton key={type} height={theme.typography.body.lineHeight * 3} />
            ))}
          </View>
        </SkeletonRegion>
      );
    }
    if (consents.isError) {
      return <ErrorView onRetry={() => void consents.refetch()} />;
    }
    const { requiredVersion, complete } = consents.data;
    const granted = new Map(
      consents.data.consents
        .filter((c) => c.version === requiredVersion)
        .map((c) => [c.type, c.grantedAt] as const),
    );
    const missing = CONSENT_TYPES.filter((type) => !granted.has(type));

    return (
      <>
        {CONSENT_TYPES.map((type) => {
          const [title, body] = CONSENT_TEXT[type];
          const grantedAt = granted.get(type);
          return (
            <View
              key={type}
              testID={`consent-${type}`}
              style={{
                gap: theme.spacing.xs,
                padding: theme.spacing.md,
                borderRadius: theme.radius.md,
                borderWidth: 1,
                borderColor: theme.colors.border,
                backgroundColor: theme.colors.surface,
              }}
            >
              <AppText variant="label">{t(title)}</AppText>
              <AppText tone="muted">{t(body)}</AppText>
              <AppText
                testID={`consent-${type}-status`}
                variant="caption"
                tone={grantedAt ? 'primary' : 'danger'}
              >
                {grantedAt
                  ? t('privacy.grantedAt', { date: formatDate(grantedAt, i18n.language) })
                  : t('privacy.withdrawn')}
              </AppText>
              {grantedAt && confirming !== type ? (
                <Button
                  testID={`consent-${type}-withdraw`}
                  variant="secondary"
                  label={t('privacy.withdraw')}
                  onPress={() => setConfirming(type)}
                />
              ) : null}
              {grantedAt && confirming === type ? (
                <View style={{ gap: theme.spacing.xs }}>
                  <AppText>{t('privacy.withdrawConfirm')}</AppText>
                  <Button
                    testID={`consent-${type}-confirm`}
                    variant="secondary"
                    label={t('privacy.withdrawYes')}
                    pending={withdrawing}
                    onPress={() => void onWithdraw(type)}
                  />
                  <Button
                    testID={`consent-${type}-cancel`}
                    variant="ghost"
                    label={t('privacy.withdrawCancel')}
                    onPress={() => setConfirming(null)}
                  />
                </View>
              ) : null}
            </View>
          );
        })}
        {failed ? (
          <AppText testID="consent-withdraw-failed" tone="danger" accessibilityLiveRegion="polite">
            {t('privacy.withdrawFailed')}
          </AppText>
        ) : null}
        {!complete || missing.length > 0 ? (
          <View testID="consent-missing" style={{ gap: theme.spacing.sm }}>
            <AppText tone="danger" accessibilityLiveRegion="polite">
              {t('privacy.missing', {
                names: missing.map((type) => t(CONSENT_TEXT[type][0])).join(', '),
              })}
            </AppText>
            <Button
              testID="consent-regrant"
              label={t('privacy.regrant')}
              onPress={() => router.push('/capture-consent?mode=grant')}
            />
          </View>
        ) : null}
      </>
    );
  };

  return (
    <Screen back>
      <AppText variant="title" accessibilityRole="header">
        {t('privacy.title')}
      </AppText>
      <AppText variant="heading" accessibilityRole="header">
        {t('privacy.consentsTitle')}
      </AppText>
      <AppText tone="muted">{t('privacy.consentsIntro')}</AppText>
      {renderConsents()}
      <ExportSection />
      <DeleteAccountSection />
    </Screen>
  );
}
