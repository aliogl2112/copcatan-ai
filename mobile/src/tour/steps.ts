/** Örnek (mock) sahneler: gerçek izin istenmeden uygulama içinde çizilir (§9). */
export type TourScene = 'home' | 'panel' | 'profile' | 'results' | 'settings';

/** Vurgulanan öğe kimliği; sahnedeki `TourTarget` ile eşleşir. */
export type TourTargetId =
  'start' | 'options' | 'targetGoal' | 'generate' | 'profile' | 'cards' | 'settings' | 'credits';

export type TourStep = {
  scene: TourScene;
  /** Yoksa delik açılmaz, yalnızca balon gösterilir (giriş adımı). */
  target?: TourTargetId;
  title: TourTextKey;
  body: TourTextKey;
};

type TourTextKey = `tour.steps.${string}`;

/** §9 sırası. Profil adımı şimdilik kapalı, tur 8 adım. */
export const TOUR_STEPS = [
  { scene: 'home', title: 'tour.steps.introTitle', body: 'tour.steps.introBody' },
  {
    scene: 'home',
    target: 'start',
    title: 'tour.steps.startTitle',
    body: 'tour.steps.startBody',
  },
  {
    scene: 'panel',
    target: 'options',
    title: 'tour.steps.optionsTitle',
    body: 'tour.steps.optionsBody',
  },
  {
    scene: 'panel',
    target: 'targetGoal',
    title: 'tour.steps.targetGoalTitle',
    body: 'tour.steps.targetGoalBody',
  },
  {
    scene: 'panel',
    target: 'generate',
    title: 'tour.steps.generateTitle',
    body: 'tour.steps.generateBody',
  },
  // Profil analizi bu aşamada uygulamada yok (ADR-061); açılınca bu adımı geri al.
  // {
  //   scene: 'profile',
  //   target: 'profile',
  //   title: 'tour.steps.profileTitle',
  //   body: 'tour.steps.profileBody',
  // },
  {
    scene: 'results',
    target: 'cards',
    title: 'tour.steps.cardsTitle',
    body: 'tour.steps.cardsBody',
  },
  {
    scene: 'settings',
    target: 'settings',
    title: 'tour.steps.settingsTitle',
    body: 'tour.steps.settingsBody',
  },
  {
    scene: 'home',
    target: 'credits',
    title: 'tour.steps.creditsTitle',
    body: 'tour.steps.creditsBody',
  },
] as const satisfies readonly TourStep[];
