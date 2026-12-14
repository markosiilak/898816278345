import { afterEach, describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import DemandForecast from '@/components/DemandForecast';
import { renderWithTheme } from '@/test/render';

const naiveResponse = {
  product: 'Diesel',
  modelCode: 'naive',
  mape: 4.33,
  naiveMape: 4.3,
  windowsWon: 2,
  windows: 3,
  points: [{ month: '2026-12-01', litres: 60097866, lower80: 56571380, upper80: 64478416 }],
};

afterEach(() => vi.restoreAllMocks());

describe('DemandForecast', () => {
  it('says the baseline is served and shows the window count', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(naiveResponse)));
    renderWithTheme(<DemandForecast product="Diesel" />);

    expect(await screen.findByText(/Kasutusel naiivne prognoos/)).toBeInTheDocument();
    expect(screen.getByText(/mudel võitis 2 \/ 3 12-kuu aknast/)).toBeInTheDocument();
  });

  it('shows a clear message when there is no history', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      new Response(JSON.stringify({ ...naiveResponse, modelCode: 'no-history', points: [] })),
    );
    renderWithTheme(<DemandForecast product="Diesel" />);

    expect(await screen.findByText('Prognoosiks on müügiandmeid liiga vähe.')).toBeInTheDocument();
  });
});
