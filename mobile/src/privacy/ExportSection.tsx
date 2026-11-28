import { useState } from 'react';
import { View } from 'react-native';
import { useTranslation } from 'react-i18next';

import { AppText } from '../components/AppText';
import { Button } from '../components/Button';
import { useTheme } from '../theme/ThemeProvider';
import { exportMyData, type ExportOutcome } from './dataExport';

const MESSAGE = {
  shared: 'privacy.exportShared',
  rateLimited: 'privacy.exportRateLimited',
  tooLarge: 'privacy.exportTooLarge',
  failed: 'privacy.exportFailed',
} as const satisfies Record<Exclude<ExportOutcome, 'dismissed'>, string>;

/** "Verilerimi indir": sunucudaki verinin JSON kopyası paylaşım sayfasıyla (§8, ADR-050). */
export function ExportSection() {
  const { t } = useTranslation();
  const theme = useTheme();
  const [pending, setPending] = useState(false);
  const [outcome, setOutcome] = useState<ExportOutcome | null>(null);

  const onExport = async () => {
    setPending(true);
    setOutcome(null);
    try {
      setOutcome(await exportMyData(t('privacy.exportTitle')));
    } finally {
      setPending(false);
    }
  };

  return (
    <View style={{ gap: theme.spacing.sm }}>
      <AppText variant="heading" accessibilityRole="header">
        {t('privacy.exportTitle')}
      </AppText>
      <AppText tone="muted">{t('privacy.exportBody')}</AppText>
      <Button
        testID="privacy-export"
        variant="secondary"
        label={t('privacy.export')}
        pending={pending}
        onPress={() => void onExport()}
      />
      {outcome && outcome !== 'dismissed' ? (
        <AppText
          testID="privacy-export-result"
          tone={outcome === 'shared' ? 'default' : 'danger'}
          accessibilityLiveRegion="polite"
        >
          {t(MESSAGE[outcome])}
        </AppText>
      ) : null}
    </View>
  );
}
