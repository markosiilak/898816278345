import { afterEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor, fireEvent } from '@testing-library/react';
import CountyMap from '@/components/CountyMap';
import { renderWithTheme } from '@/test/render';
import type { CountySalesSummary } from '@/api/types';

const county = (name: string, petrol: number | null, diesel: number | null): CountySalesSummary => ({
  county: name,
  petrolLitres: 1_000_000,
  petrolChangePct: petrol,
  dieselLitres: 2_000_000,
  dieselChangePct: diesel,
});

const counties = [county('Harjumaa', 3.8, -0.2), county('Hiiumaa', 0.8, null)];

const geo = {
  type: 'FeatureCollection',
  features: [
    { type: 'Feature', properties: { shapeName: 'Harju maakond' }, geometry: square(25.0, 59.2) },
    { type: 'Feature', properties: { shapeName: 'Hiiu maakond' }, geometry: square(22.6, 58.9) },
  ],
};

function square(lon: number, lat: number) {
  return {
    type: 'Polygon',
    coordinates: [
      [
        [lon, lat],
        [lon + 0.5, lat],
        [lon + 0.5, lat + 0.3],
        [lon, lat + 0.3],
        [lon, lat],
      ],
    ],
  };
}

afterEach(() => vi.restoreAllMocks());

describe('CountyMap', () => {
  it('starts on Harjumaa when nothing is stored', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(geo)));
    renderWithTheme(<CountyMap counties={counties} />);

    expect(await screen.findByText('Harjumaa')).toBeInTheDocument();
  });

  it('restores the county the reader chose last time', async () => {
    window.localStorage.setItem('fpc.demand.county', 'Hiiu maakond');
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(geo)));
    renderWithTheme(<CountyMap counties={counties} />);

    expect(await screen.findByText('Hiiumaa')).toBeInTheDocument();
  });

  it('ignores a corrupted stored value and falls back to Harjumaa', async () => {
    window.localStorage.setItem('fpc.demand.county', '<script>');
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(geo)));
    renderWithTheme(<CountyMap counties={counties} />);

    expect(await screen.findByText('Harjumaa')).toBeInTheDocument();
  });

  it('saves a click to localStorage', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(geo)));
    const { container } = renderWithTheme(<CountyMap counties={counties} />);

    await waitFor(() => expect(container.querySelectorAll('path').length).toBe(2));
    const hiiumaa = container.querySelectorAll('path')[1];
    if (!hiiumaa) throw new Error('Hiiumaa path was not rendered');
    fireEvent.click(hiiumaa);

    expect(window.localStorage.getItem('fpc.demand.county')).toBe('Hiiu maakond');
  });

  it('shows a notice when the boundary file cannot be loaded', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response('nope', { status: 404 }));
    renderWithTheme(<CountyMap counties={counties} />);

    expect(await screen.findByText(/Maakondade piire ei õnnestunud laadida/)).toBeInTheDocument();
  });
});
