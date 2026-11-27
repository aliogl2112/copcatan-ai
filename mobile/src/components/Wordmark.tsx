import { AppText } from './AppText';

/**
 * `çöpçatan` + `.ai` (§10). Degrade (secondary → primary) SVG/maske gerektirir; F9 marka varlıklarıyla
 * gelir. Şimdilik `.ai` tek renk (secondary değil primary; AA kontrastı garanti).
 */
export function Wordmark() {
  return (
    <AppText variant="display" accessibilityRole="header" accessibilityLabel="çöpçatan.ai">
      çöpçatan
      <AppText variant="display" tone="primary">
        .ai
      </AppText>
    </AppText>
  );
}
