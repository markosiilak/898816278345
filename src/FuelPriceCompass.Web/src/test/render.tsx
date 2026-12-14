import { MantineProvider } from '@mantine/core';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, type RenderOptions } from '@testing-library/react';
import type { ReactElement } from 'react';
import { theme } from '@/lib/theme';

// Every component is rendered inside the same Mantine theme and a fresh query client the app uses.
// Retries are off so a failing request shows its error in the test instead of after a delay.
export function renderWithTheme(ui: ReactElement, options?: RenderOptions) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MantineProvider theme={theme}>{ui}</MantineProvider>
    </QueryClientProvider>,
    options,
  );
}
