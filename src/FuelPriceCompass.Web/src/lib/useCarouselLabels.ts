import { useEffect, type RefObject } from 'react';
import { useTranslation } from 'react-i18next';

// Mantine Carousel hard-codes English accessibility labels ("Slide 2 of 4", "Go to slide 3") and has no
// prop to change them, so a Estonian or Russian reader's screen reader would hear English. This rewrites the
// labels inside the given element after every render and when the carousel announces a new slide.
export function useCarouselLabels(root: RefObject<HTMLElement | null>) {
  const { t, i18n } = useTranslation();

  useEffect(() => {
    const element = root.current;
    if (!element) return;

    const apply = () => {
      const indicators = element.querySelectorAll<HTMLElement>('[role="tab"]');
      const total = indicators.length;
      indicators.forEach((indicator, index) => {
        indicator.setAttribute('aria-label', t('carousel.goTo', { n: index + 1 }));
      });
      element.querySelector('[role="tablist"]')?.setAttribute('aria-label', t('carousel.slides'));
      element.querySelectorAll('[aria-roledescription="slide"]').forEach((slide) => {
        slide.setAttribute('aria-label', t('carousel.slide'));
      });
      const status = element.querySelector<HTMLElement>('[role="status"]');
      const selected = [...indicators].findIndex(
        (indicator) => indicator.getAttribute('aria-selected') === 'true',
      );
      if (status && total > 0 && selected >= 0) {
        const text = t('carousel.position', { n: selected + 1, total });
        if (status.textContent !== text) status.textContent = text;
      }
    };

    apply();
    const observer = new MutationObserver(apply);
    observer.observe(element, {
      subtree: true,
      childList: true,
      characterData: true,
      attributes: true,
      attributeFilter: ['aria-selected'],
    });
    return () => observer.disconnect();
  }, [root, t, i18n.language]);
}
