import { useEffect } from 'react';
import { NavigationType, useLocation, useNavigationType } from 'react-router-dom';

// BrowserRouter does not touch the scroll position (ScrollRestoration exists only for data routers), so a link
// clicked at the bottom of one page would open the next page at the same depth. A new page (a link click) starts
// at the top. Back and forward (POP) are left alone: the browser restores the earlier position itself, which is
// what a reader expects. A hash link is left to the browser too, so it can scroll to its anchor.
export default function ScrollToTop() {
  const { pathname, hash } = useLocation();
  const navigationType = useNavigationType();

  useEffect(() => {
    if (navigationType === NavigationType.Pop || hash) return;
    // Instant, not smooth: this is a page change, not an animation, so it also respects prefers-reduced-motion.
    window.scrollTo({ top: 0, left: 0, behavior: 'instant' });
  }, [pathname, hash, navigationType]);

  return null;
}
