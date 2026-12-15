import { useEffect, useState, type ReactNode } from 'react';
import { View } from 'react-native';
import { useTranslation } from 'react-i18next';

import { AppText } from '../components/AppText';
import { Skeleton, SkeletonRegion } from '../components/Skeleton';
import { Wordmark } from '../components/Wordmark';
import { useTheme } from '../theme/ThemeProvider';
import { minTouchSize, type ColorTokens } from '../theme/tokens';
import { TourTarget } from './Spotlight';
import type { TourScene } from './steps';

/**
 * Turun örnek (mock) ekranları (§9). Gerçek izin istenmez, ekran okunmaz, ağ isteği yapılmaz; overlay paneli
 * uygulama içinde aynı metinlerle (overlay.* anahtarları) taklit edilir. Dokunulamaz ve TalkBack'ten gizlidir.
 */

/** Örnek skeleton süresi: kartlar gelmeden önce yükleme durumu gösterilir (§9). */
export const MOCK_LOADING_MS = 900;

function Chip({ label, selected }: { label: string; selected?: boolean }) {
  const theme = useTheme();
  return (
    <View
      style={{
        minHeight: minTouchSize - theme.spacing.sm,
        justifyContent: 'center',
        paddingHorizontal: theme.spacing.md,
        borderRadius: theme.radius.pill,
        borderWidth: 1,
        borderColor: selected ? theme.colors.primary : theme.colors.border,
        backgroundColor: selected ? theme.colors.surface2 : 'transparent',
      }}
    >
      <AppText variant="caption" tone={selected ? 'primary' : 'default'}>
        {label}
      </AppText>
    </View>
  );
}

function Row({ children }: { children: ReactNode }) {
  const theme = useTheme();
  return (
    <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: theme.spacing.sm }}>
      {children}
    </View>
  );
}

function MockButton({
  label,
  variant = 'primary',
}: {
  label: string;
  variant?: 'primary' | 'secondary';
}) {
  const theme = useTheme();
  return (
    <View
      style={{
        minHeight: minTouchSize,
        alignItems: 'center',
        justifyContent: 'center',
        borderRadius: theme.radius.pill,
        paddingHorizontal: theme.spacing.lg,
        backgroundColor: variant === 'primary' ? theme.colors.primary : theme.colors.surface2,
      }}
    >
      <AppText variant="label" tone={variant === 'primary' ? 'onPrimary' : 'primary'}>
        {label}
      </AppText>
    </View>
  );
}

function Card({ children }: { children: ReactNode }) {
  const theme = useTheme();
  return (
    <View
      style={{
        backgroundColor: theme.colors.surface,
        borderRadius: theme.radius.md,
        padding: theme.spacing.md,
        gap: theme.spacing.sm,
      }}
    >
      {children}
    </View>
  );
}

function Frame({ children, bottom }: { children: ReactNode; bottom?: boolean }) {
  const { t } = useTranslation();
  const theme = useTheme();
  return (
    <View
      style={{
        flex: 1,
        padding: theme.spacing.lg,
        gap: theme.spacing.md,
        justifyContent: bottom ? 'flex-end' : 'flex-start',
        backgroundColor: theme.colors.background,
      }}
    >
      <AppText variant="caption" tone="muted">
        {t('tour.mockNotice')}
      </AppText>
      {children}
    </View>
  );
}

function HomeScene() {
  const { t } = useTranslation();
  const theme = useTheme();
  return (
    <Frame>
      <Wordmark />
      <TourTarget id="credits">
        <Card>
          <AppText variant="heading">{t('credits.title')}</AppText>
          <AppText>{t('credits.balance', { value: 10 })}</AppText>
          <MockButton variant="secondary" label={t('credits.buy')} />
        </Card>
      </TourTarget>
      <AppText tone="muted">{t('home.statusInactive')}</AppText>
      <View style={{ flex: 1 }} />
      <TourTarget id="start" style={{ gap: theme.spacing.md }}>
        <View
          style={{
            alignSelf: 'flex-end',
            width: minTouchSize + theme.spacing.md,
            height: minTouchSize + theme.spacing.md,
            borderRadius: theme.radius.pill,
            backgroundColor: theme.colors.primary,
            alignItems: 'center',
            justifyContent: 'center',
          }}
        >
          <View
            style={{
              width: theme.spacing.md,
              height: theme.spacing.md,
              borderRadius: theme.radius.pill,
              backgroundColor: theme.colors.onPrimary,
            }}
          />
        </View>
        <MockButton label={t('home.start')} />
      </TourTarget>
    </Frame>
  );
}

function PanelScene() {
  const { t } = useTranslation();
  const theme = useTheme();
  return (
    <Frame bottom>
      <Card>
        <TourTarget id="options" style={{ gap: theme.spacing.sm }}>
          <AppText variant="label">{t('overlay.modeTitle')}</AppText>
          <Row>
            <Chip label={t('overlay.modeChat')} selected />
            <Chip label={t('overlay.modeImage')} />
            {/* Profil analizi şimdilik kapalı (ADR-061): <Chip label={t('overlay.modeProfile')} /> */}
          </Row>
          <AppText variant="label">{t('overlay.genderUserTitle')}</AppText>
          <Row>
            <Chip label={t('overlay.genderFemale')} />
            <Chip label={t('overlay.genderMale')} selected />
          </Row>
          <AppText variant="label">{t('overlay.genderOtherTitle')}</AppText>
          <Row>
            <Chip label={t('overlay.genderFemale')} selected />
            <Chip label={t('overlay.genderMale')} />
          </Row>
          <AppText variant="label">{t('overlay.ageTitle')}</AppText>
          <Row>
            <Chip label={t('overlay.ageAuto')} selected />
            <Chip label={t('overlay.ageManual')} />
          </Row>
        </TourTarget>
        <TourTarget id="targetGoal" style={{ gap: theme.spacing.sm }}>
          <AppText variant="label">{t('overlay.targetTitle')}</AppText>
          <Row>
            <Chip label={t('overlay.targetGeneral')} selected />
            <Chip label={t('overlay.targetSelected')} />
          </Row>
        </TourTarget>
        <TourTarget id="generate" style={{ gap: theme.spacing.sm }}>
          <AppText variant="caption" tone="muted">
            {t('overlay.creditsLeft', { count: 10 })}
          </AppText>
          <MockButton label={t('overlay.analyze')} />
        </TourTarget>
      </Card>
    </Frame>
  );
}

function ProfileScene() {
  const { t } = useTranslation();
  const theme = useTheme();
  return (
    <Frame bottom>
      <Card>
        <Row>
          <Chip label={t('overlay.modeChat')} />
          <Chip label={t('overlay.modeImage')} />
          <Chip label={t('overlay.modeProfile')} selected />
        </Row>
        <TourTarget id="profile" style={{ gap: theme.spacing.sm }}>
          <AppText variant="caption" tone="muted">
            {t('overlay.profileHint')}
          </AppText>
          <MockButton variant="secondary" label={t('overlay.profileAdd')} />
          <AppText variant="caption">{t('overlay.profileCount', { screens: 3, cost: 2 })}</AppText>
          <MockButton label={t('overlay.analyze')} />
        </TourTarget>
      </Card>
    </Frame>
  );
}

/** Kart tonu sabittir; her kartta yalnızca kendi tonunu güçlendiren düğme ve "Daha mesafeli" (ADR-061). */
type Tone = { label: string; text: string; color: keyof ColorTokens; actions: string[] };

function ResultsScene() {
  const { t } = useTranslation();
  const theme = useTheme();
  const [loading, setLoading] = useState(true);
  useEffect(() => {
    const timer = setTimeout(() => setLoading(false), MOCK_LOADING_MS);
    return () => clearTimeout(timer);
  }, []);
  const tones: Tone[] = [
    {
      label: t('overlay.toneFriendly'),
      text: t('tour.sampleFriendly'),
      color: 'toneFriendly',
      actions: [t('overlay.moreFriendly'), t('overlay.moreDistant')],
    },
    {
      label: t('overlay.toneFlirty'),
      text: t('tour.sampleFlirty'),
      color: 'toneFlirty',
      actions: [t('overlay.moreDistant'), t('overlay.moreFlirty')],
    },
    {
      label: t('overlay.toneBold'),
      text: t('tour.sampleBold'),
      color: 'toneBold',
      actions: [t('overlay.moreDistant'), t('overlay.moreBold')],
    },
  ];
  return (
    <Frame bottom>
      <TourTarget id="cards" style={{ gap: theme.spacing.sm }}>
        {loading ? (
          <SkeletonRegion>
            <View style={{ gap: theme.spacing.sm }}>
              {tones.map((tone) => (
                <Skeleton
                  key={tone.color}
                  height={theme.spacing.xxl * 2}
                  radius={theme.radius.md}
                  delayMs={0}
                />
              ))}
            </View>
          </SkeletonRegion>
        ) : (
          tones.map((tone, index) => (
            <Card key={tone.color}>
              <AppText variant="label" style={{ color: theme.colors[tone.color] }}>
                {tone.label}
              </AppText>
              <AppText testID={`tour-sample-${index}`}>{tone.text}</AppText>
              {index === 0 ? (
                <Row>
                  <Chip label={t('overlay.copy')} />
                  <Chip label={t('overlay.edit')} />
                  <Chip label={t('overlay.regenerate')} />
                </Row>
              ) : null}
              <Row>
                {tone.actions.map((action) => (
                  <Chip key={action} label={action} />
                ))}
              </Row>
            </Card>
          ))
        )}
      </TourTarget>
    </Frame>
  );
}

function SettingsScene() {
  const { t, i18n } = useTranslation();
  const theme = useTheme();
  return (
    <Frame>
      <AppText variant="title">{t('settings.title')}</AppText>
      <TourTarget id="settings" style={{ gap: theme.spacing.sm }}>
        <AppText variant="heading">{t('settings.language')}</AppText>
        <Row>
          <Chip label={t('settings.languageTr')} selected={i18n.language === 'tr'} />
          <Chip label={t('settings.languageEn')} selected={i18n.language === 'en'} />
        </Row>
        <AppText variant="heading">{t('settings.theme')}</AppText>
        <Row>
          <Chip label={t('settings.themeSystem')} selected />
          <Chip label={t('settings.themeLight')} />
          <Chip label={t('settings.themeDark')} />
        </Row>
        <MockButton variant="secondary" label={t('settings.replayTour')} />
      </TourTarget>
    </Frame>
  );
}

export function MockScene({ scene }: { scene: TourScene }) {
  switch (scene) {
    case 'home':
      return <HomeScene />;
    case 'panel':
      return <PanelScene />;
    case 'profile':
      return <ProfileScene />;
    case 'results':
      return <ResultsScene />;
    case 'settings':
      return <SettingsScene />;
  }
}
