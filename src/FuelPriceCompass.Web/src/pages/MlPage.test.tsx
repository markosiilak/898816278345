import { afterEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import MlPage from '@/pages/MlPage';
import { renderWithTheme } from '@/test/render';

const forecast = {
  product: 'Diesel',
  modelDescription: '',
  modelCode: 'naive',
  metrics: {
    model: '',
    mae: 0.04,
    mape: 2.4,
    naiveMae: 0.05,
    naiveMape: 2.9,
    backtestWeeks: 52,
    windowsWon: 1,
    windows: 6,
  },
  points: [{ week: '2026-12-14', point: 1.95, lower80: 1.9, upper80: 2 }],
};

// One fetch mock for the whole page: the model endpoint answers `ask`, the rest get plausible data.
function mockApi(ask: () => Response) {
  return vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
    const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
    if (url.includes('/api/ask') && init?.method === 'POST') return Promise.resolve(ask());
    if (url.includes('/api/forecast')) return Promise.resolve(new Response(JSON.stringify(forecast)));
    return Promise.resolve(new Response('{}', { status: 404 }));
  });
}

function submit(text: string) {
  fireEvent.change(screen.getByRole('textbox'), { target: { value: text } });
  fireEvent.submit(screen.getByRole('search'));
}

afterEach(() => vi.restoreAllMocks());

describe('MlPage', () => {
  it('shows the language model answer and says where it came from', async () => {
    mockApi(() => new Response(JSON.stringify({ answer: 'Naiivne on kasutusel.', source: 'gemini' })));
    renderWithTheme(
      <MemoryRouter>
        <MlPage />
      </MemoryRouter>,
    );

    submit('miks diisel on baseline?');

    expect(await screen.findByText('Naiivne on kasutusel.')).toBeInTheDocument();
    expect(screen.getByText(/Google Gemini/, { selector: 'p' })).toBeInTheDocument();
  });

  it('falls back to the keyword rules when the model is unavailable', async () => {
    mockApi(() => new Response(JSON.stringify({ answer: null, source: 'unavailable' })));
    renderWithTheme(
      <MemoryRouter>
        <MlPage />
      </MemoryRouter>,
    );

    submit('kui suur on mape?');

    expect(await screen.findByText(/MAPE on 2,4%/)).toBeInTheDocument();
  });

  it('says so when neither the model nor the rules understand the question', async () => {
    mockApi(() => new Response(JSON.stringify({ answer: null, source: 'unavailable' })));
    renderWithTheme(
      <MemoryRouter>
        <MlPage />
      </MemoryRouter>,
    );

    submit('blah blah');

    expect(await screen.findByText(/ei tuvastanud/)).toBeInTheDocument();
  });
});
