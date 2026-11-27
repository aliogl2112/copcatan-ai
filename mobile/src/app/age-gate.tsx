import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { TextInput, View } from 'react-native';
import { useTranslation } from 'react-i18next';
import { z } from 'zod';

import { isAdult, validateBirthDate } from '../ageGate/age';
import { useSession } from '../auth/session';
import { AppText } from '../components/AppText';
import { Button } from '../components/Button';
import { Screen } from '../components/Screen';
import { Wordmark } from '../components/Wordmark';
import { useTheme } from '../theme/ThemeProvider';
import { minTouchSize } from '../theme/tokens';

// Sabit regex'ler (Semgrep detect-non-literal-regexp).
const schema = z.object({
  day: z.string().regex(/^\d{1,2}$/),
  month: z.string().regex(/^\d{1,2}$/),
  year: z.string().regex(/^\d{4}$/),
});

type FormValues = z.infer<typeof schema>;

type FieldName = keyof FormValues;

const FIELDS: readonly { name: FieldName; maxLength: number; flex: number }[] = [
  { name: 'day', maxLength: 2, flex: 1 },
  { name: 'month', maxLength: 2, flex: 1 },
  { name: 'year', maxLength: 4, flex: 1.6 },
];

/**
 * Nötr doğum tarihi ekranı (§4.6): "18 yaşından büyük müsün?" gibi yönlendirici soru yok, sonuç ipucu yok.
 * Doğum tarihi yalnızca bu bileşenin belleğinde yaşar; kaydedilmez, gönderilmez.
 */
export default function AgeGateScreen() {
  const { t } = useTranslation();
  const theme = useTheme();
  const submitAge = useSession((s) => s.submitAge);
  const [dateError, setDateError] = useState<'invalidDate' | 'futureDate' | null>(null);
  const [pending, setPending] = useState(false);
  const { control, handleSubmit } = useForm<FormValues>({
    resolver: zodResolver(schema),
    defaultValues: { day: '', month: '', year: '' },
  });

  const labels: Record<FieldName, { label: string; placeholder: string }> = {
    day: { label: t('ageGate.day'), placeholder: t('ageGate.dayPlaceholder') },
    month: { label: t('ageGate.month'), placeholder: t('ageGate.monthPlaceholder') },
    year: { label: t('ageGate.year'), placeholder: t('ageGate.yearPlaceholder') },
  };

  const onValid = async (values: FormValues) => {
    const birth = {
      day: Number(values.day),
      month: Number(values.month),
      year: Number(values.year),
    };
    const now = new Date();
    const error = validateBirthDate(birth, now);
    setDateError(error);
    if (error) {
      return;
    }
    setPending(true);
    try {
      await submitAge(isAdult(birth, now));
    } finally {
      setPending(false);
    }
  };

  return (
    <Screen
      footer={
        <Button
          testID="age-gate-submit"
          label={t('common.continue')}
          pending={pending}
          onPress={handleSubmit(onValid, () => setDateError('invalidDate'))}
        />
      }
    >
      <Wordmark />
      <AppText variant="title" accessibilityRole="header">
        {t('ageGate.title')}
      </AppText>
      <AppText tone="muted">{t('ageGate.subtitle')}</AppText>
      <View style={{ flexDirection: 'row', gap: theme.spacing.sm }}>
        {FIELDS.map((field) => (
          <View key={field.name} style={{ flex: field.flex, gap: theme.spacing.xs }}>
            <AppText variant="caption" tone="muted">
              {labels[field.name].label}
            </AppText>
            <Controller
              control={control}
              name={field.name}
              render={({ field: { onChange, onBlur, value } }) => (
                <TextInput
                  testID={`age-gate-${field.name}`}
                  accessibilityLabel={labels[field.name].label}
                  value={value}
                  onBlur={onBlur}
                  onChangeText={(text) => onChange(text.replace(/\D/g, ''))}
                  placeholder={labels[field.name].placeholder}
                  placeholderTextColor={theme.colors.textMuted}
                  keyboardType="number-pad"
                  maxLength={field.maxLength}
                  autoComplete="off"
                  importantForAutofill="no"
                  maxFontSizeMultiplier={2}
                  style={[
                    theme.typography.body,
                    {
                      minHeight: minTouchSize,
                      color: theme.colors.text,
                      backgroundColor: theme.colors.surface,
                      borderColor: theme.colors.border,
                      borderWidth: 1,
                      borderRadius: theme.radius.sm,
                      paddingHorizontal: theme.spacing.md,
                    },
                  ]}
                />
              )}
            />
          </View>
        ))}
      </View>
      {dateError ? (
        <AppText tone="danger" accessibilityRole="alert" testID="age-gate-error">
          {t(`ageGate.${dateError}`)}
        </AppText>
      ) : null}
    </Screen>
  );
}
