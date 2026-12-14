import { useEffect, useRef, useState } from 'react';
import type { ReactNode } from 'react';
import { tokens } from '@/lib/theme';

interface RevealOnScrollProps {
  children: ReactNode;
  /** Delay in ms, so neighbouring blocks in a row can appear one after another. */
  delay?: number;
}

// Users who prefer reduced motion, and browsers without IntersectionObserver, see the block at once.
function showsImmediately() {
  return (
    typeof IntersectionObserver === 'undefined' ||
    window.matchMedia('(prefers-reduced-motion: reduce)').matches
  );
}

// Wraps a block so it fades in and rises once it scrolls into view. It plays once, so scrolling back
// up never hides content again.
export default function RevealOnScroll({ children, delay = 0 }: RevealOnScrollProps) {
  const ref = useRef<HTMLDivElement>(null);
  const [visible, setVisible] = useState(showsImmediately);

  useEffect(() => {
    const node = ref.current;
    if (visible || !node) return undefined;

    const observer = new IntersectionObserver(
      ([entry]) => {
        if (entry?.isIntersecting) {
          setVisible(true);
          observer.disconnect();
        }
      },
      { threshold: tokens.motion.revealThreshold },
    );
    observer.observe(node);
    return () => observer.disconnect();
  }, [visible]);

  return (
    <div
      ref={ref}
      className="fpc-scroll-reveal"
      data-visible={visible}
      style={{ transitionDelay: `${delay}ms`, height: '100%' }}
    >
      {children}
    </div>
  );
}
