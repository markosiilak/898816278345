import { useMemo } from 'react';
import type { ReactNode } from 'react';
import { tokens } from '@/lib/theme';

interface AnimatedRevealProps {
  children: ReactNode;
  /** Any value that changes when the animation should replay, e.g. the slide that became active. */
  trigger?: unknown;
  duration?: number;
}

// Reusable entrance animation: content fades in and slides up, and the whole subtree remounts
// whenever `trigger` changes so the animation replays (carousel slides, filters, tab switches).
export default function AnimatedReveal({
  children,
  trigger,
  duration = tokens.motion.revealMs,
}: AnimatedRevealProps) {
  // A new key remounts the subtree, which restarts the CSS animation. The key is recomputed only when
  // the trigger changes, so it changes exactly when the animation should replay.
  // `trigger` is not read in the body on purpose: changing it is the only reason to recompute the key.
  // eslint-disable-next-line react-hooks/exhaustive-deps
  const animationKey = useMemo(() => crypto.randomUUID(), [trigger]);

  return (
    <div key={animationKey} className="fpc-reveal" style={{ animationDuration: `${duration}ms` }}>
      {children}
    </div>
  );
}
