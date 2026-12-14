import { useState } from 'react';

export function usePreference<T extends string>(key: string, fallback: NoInfer<T>, values: readonly T[]) {
  const [value, setValue] = useState<T>(() => {
    try {
      const saved = localStorage.getItem(key);
      return values.find((option) => option === saved) ?? fallback;
    } catch {
      return fallback;
    }
  });

  function save(next: T) {
    setValue(next);
    try {
      localStorage.setItem(key, next);
    } catch {
      // Настройка продолжает действовать до перезагрузки страницы.
    }
  }

  return [value, save] as const;
}
