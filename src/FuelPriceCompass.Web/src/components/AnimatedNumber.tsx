import { useEffect, useRef, useState } from 'react';
import { tokens } from '@/lib/theme';

interface AnimatedNumberProps {
  value: number;
  format: (value: number) => string;
  duration?: number;
}

// Counts from the previous value to the new one so a price change is visible as motion.
// The first render counts up from zero; reduced-motion users get the final value immediately.
export default function AnimatedNumber({
  value,
  format,
  duration = tokens.motion.countUpMs,
}: AnimatedNumberProps) {
  const [display, setDisplay] = useState(0);
  const displayRef = useRef(0);
  const frameRef = useRef(0);

  useEffect(() => {
    const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    const from = displayRef.current;

    if (reduceMotion || from === value) {
      displayRef.current = value;
      setDisplay(value);
      return;
    }

    const start = performance.now();
    const step = (now: number) => {
      const progress = Math.min((now - start) / duration, 1);
      // Ease-in-out: the digits visibly roll through the range instead of jumping to the end value
      // in the first few frames, which is what an ease-out curve does.
      const eased = progress < 0.5 ? 4 * progress ** 3 : 1 - (-2 * progress + 2) ** 3 / 2;
      const next = from + (value - from) * eased;
      displayRef.current = next;
      setDisplay(next);

      if (progress < 1) {
        frameRef.current = requestAnimationFrame(step);
      } else {
        displayRef.current = value;
        setDisplay(value);
      }
    };

    frameRef.current = requestAnimationFrame(step);
    return () => cancelAnimationFrame(frameRef.current);
  }, [value, duration]);

  return <span style={{ fontVariantNumeric: 'tabular-nums' }}>{format(display)}</span>;
}
