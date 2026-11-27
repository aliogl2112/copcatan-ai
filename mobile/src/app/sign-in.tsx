import { useState } from 'react';
import { useTranslation } from 'react-i18next';

import { lockAfterServerRestriction, useSession } from '../auth/session';
import { classifySignInError, type SignInErrorKey } from '../auth/signInErrors';
import { AppText } from '../components/AppText';
import { Button } from '../components/Button';
import { Checkbox } from '../components/Checkbox';
import { Screen } from '../components/Screen';
import { Wordmark } from '../components/Wordmark';

/** Google ile giriş + kullanım koşulları ve 18+ beyanı (§2, §4.6, §7). */
export default function SignInScreen() {
  const { t } = useTranslation();
  const signIn = useSession((s) => s.signIn);
  const [acceptTerms, setAcceptTerms] = useState(false);
  const [confirmAdult, setConfirmAdult] = useState(false);
  const [pending, setPending] = useState(false);
  const [errorKey, setErrorKey] = useState<SignInErrorKey | null>(null);

  const onPress = async () => {
    setPending(true);
    setErrorKey(null);
    try {
      await signIn();
    } catch (error) {
      const result = classifySignInError(error);
      if (result.kind === 'ageRestricted') {
        await lockAfterServerRestriction();
        return;
      }
      setErrorKey(result.key);
    } finally {
      setPending(false);
    }
  };

  return (
    <Screen
      footer={
        <Button
          testID="sign-in-google"
          label={t('signIn.button')}
          pending={pending}
          disabled={!acceptTerms || !confirmAdult}
          onPress={onPress}
        />
      }
    >
      <Wordmark />
      <AppText variant="title" accessibilityRole="header">
        {t('signIn.title')}
      </AppText>
      <AppText tone="muted">{t('signIn.subtitle')}</AppText>
      <Checkbox
        testID="sign-in-terms"
        label={t('signIn.acceptTerms')}
        checked={acceptTerms}
        onChange={setAcceptTerms}
      />
      <Checkbox
        testID="sign-in-adult"
        label={t('signIn.confirmAdult')}
        checked={confirmAdult}
        onChange={setConfirmAdult}
      />
      {errorKey ? (
        <AppText tone="danger" accessibilityRole="alert" testID="sign-in-error">
          {t(errorKey)}
        </AppText>
      ) : null}
    </Screen>
  );
}
