import { afterEach, describe, expect, it, vi } from 'vitest';
import { act, render, screen } from '@testing-library/react';
import RevealOnScroll from '@/components/RevealOnScroll';

type Callback = (entries: Partial<IntersectionObserverEntry>[]) => void;

// Captures the observer callback so a test can report the block entering the viewport.
function stubObserver(reduceMotion: boolean) {
  let callback: Callback | undefined;
  const disconnect = vi.fn();
  class FakeObserver {
    constructor(cb: Callback) {
      callback = cb;
    }
    observe() {}
    disconnect() {
      disconnect();
    }
  }
  vi.stubGlobal('IntersectionObserver', FakeObserver);
  vi.stubGlobal('matchMedia', (query: string) => ({
    matches: reduceMotion && query.includes('reduce'),
    addEventListener: () => {},
    removeEventListener: () => {},
  }));
  return {
    enter: () => act(() => callback?.([{ isIntersecting: true }])),
    disconnect,
  };
}

describe('RevealOnScroll', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('stays hidden until the block scrolls into view, then stays visible', () => {
    const observer = stubObserver(false);
    const { container } = render(
      <RevealOnScroll>
        <p>Plokk</p>
      </RevealOnScroll>,
    );
    const wrapper = container.firstElementChild as HTMLElement;
    expect(wrapper.dataset.visible).toBe('false');

    observer.enter();

    expect(wrapper.dataset.visible).toBe('true');
    expect(screen.getByText('Plokk')).toBeTruthy();
    expect(observer.disconnect).toHaveBeenCalled();
  });

  it('shows the block at once for reduced motion', () => {
    stubObserver(true);
    const { container } = render(
      <RevealOnScroll>
        <p>Plokk</p>
      </RevealOnScroll>,
    );
    expect((container.firstElementChild as HTMLElement).dataset.visible).toBe('true');
  });

  it('applies the delay as a transition delay', () => {
    stubObserver(false);
    const { container } = render(
      <RevealOnScroll delay={120}>
        <p>Plokk</p>
      </RevealOnScroll>,
    );
    expect((container.firstElementChild as HTMLElement).style.transitionDelay).toBe('120ms');
  });
});
