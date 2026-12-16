import { act, render } from '@testing-library/react';
import { Link, MemoryRouter, Route, Routes, useNavigate } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import ScrollToTop from '@/components/ScrollToTop';

function Back() {
  const navigate = useNavigate();
  return <button onClick={() => void navigate(-1)}>back</button>;
}

function renderApp() {
  return render(
    <MemoryRouter initialEntries={['/']}>
      <ScrollToTop />
      <Routes>
        <Route path="/" element={<Link to="/prices">open</Link>} />
        <Route path="/prices" element={<Back />} />
      </Routes>
    </MemoryRouter>,
  );
}

describe('ScrollToTop', () => {
  afterEach(() => vi.restoreAllMocks());

  it('scrolls to the top when a link opens a new page', () => {
    const scrollTo = vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
    const { getByText } = renderApp();
    scrollTo.mockClear();

    act(() => getByText('open').click());

    expect(scrollTo).toHaveBeenCalledWith({ top: 0, left: 0, behavior: 'instant' });
  });

  it('leaves the position alone on back and forward', () => {
    const scrollTo = vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
    const { getByText } = renderApp();
    act(() => getByText('open').click());
    scrollTo.mockClear();

    act(() => getByText('back').click());

    expect(scrollTo).not.toHaveBeenCalled();
  });
});
