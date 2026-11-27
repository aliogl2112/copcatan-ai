import { createContext, useCallback, useContext, useMemo, useState, type ReactNode } from 'react';
import { useColorScheme } from 'react-native';

import { kv, prefKeys } from '../storage/kv';
import { buildTheme, type ColorScheme, type Theme } from './tokens';

/** Sistem / Açık / Koyu, varsayılan sistem; anlık geçiş (§10). */
export type ThemePreference = 'system' | 'light' | 'dark';

const PREFERENCES: readonly ThemePreference[] = ['system', 'light', 'dark'];

export function readThemePreference(): ThemePreference {
  const stored = kv.getString(prefKeys.themePreference);
  return PREFERENCES.find((p) => p === stored) ?? 'system';
}

export function resolveScheme(
  preference: ThemePreference,
  system: string | null | undefined,
): ColorScheme {
  if (preference !== 'system') {
    return preference;
  }
  return system === 'dark' ? 'dark' : 'light';
}

type ThemeContextValue = {
  theme: Theme;
  preference: ThemePreference;
  setPreference: (preference: ThemePreference) => void;
};

const ThemeContext = createContext<ThemeContextValue | null>(null);

export function ThemeProvider({ children }: { children: ReactNode }) {
  const system = useColorScheme();
  const [preference, setPreferenceState] = useState<ThemePreference>(readThemePreference);

  const setPreference = useCallback((next: ThemePreference) => {
    kv.setString(prefKeys.themePreference, next);
    setPreferenceState(next);
  }, []);

  const value = useMemo<ThemeContextValue>(
    () => ({ theme: buildTheme(resolveScheme(preference, system)), preference, setPreference }),
    [preference, system, setPreference],
  );

  return <ThemeContext.Provider value={value}>{children}</ThemeContext.Provider>;
}

export function useThemeContext(): ThemeContextValue {
  const ctx = useContext(ThemeContext);
  if (!ctx) {
    throw new Error('ThemeProvider eksik');
  }
  return ctx;
}

export function useTheme(): Theme {
  return useThemeContext().theme;
}
