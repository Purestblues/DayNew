import { useEffect, useRef, useState, type ReactNode } from 'react';
import { AnimatePresence, motion } from 'framer-motion';

interface BottomSheetProps {
  open: boolean;
  onClose: () => void;
  title?: string;
  height?: string;
  leftAction?: ReactNode;
  rightAction?: ReactNode;
  children: ReactNode;
  /** Threshold matching Android v0.15 UX (raised to prevent accidental pull-down) */
  closeThreshold?: number;
  /** Behaves like iOS isModalInPresentation: blocks body swipe, header pull-down & backdrop dismiss */
  preventAccidentalDismiss?: boolean;
}

export function BottomSheet({
  open,
  onClose,
  title,
  height = '90dvh',
  leftAction,
  rightAction,
  children,
  closeThreshold = 132,
  preventAccidentalDismiss = false,
}: BottomSheetProps) {
  const scrollRef = useRef<HTMLDivElement | null>(null);
  const dragStartY = useRef<number | null>(null);
  const dragStartTime = useRef<number>(0);
  const [dragY, setDragY] = useState(0);
  const [dragging, setDragging] = useState(false);

  useEffect(() => {
    if (!open) {
      setDragY(0);
      setDragging(false);
    }
  }, [open]);

  // ESC closes on desktop preview
  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open, onClose]);

  const startDrag = (clientY: number) => {
    dragStartY.current = clientY;
    dragStartTime.current = Date.now();
    setDragging(true);
  };

  const moveDrag = (clientY: number) => {
    if (dragStartY.current === null) return;
    const delta = Math.max(0, clientY - dragStartY.current);
    if (preventAccidentalDismiss) {
      const rubber = Math.min(26, Math.round(delta * 0.16));
      setDragY(rubber);
    } else {
      setDragY(delta);
    }
  };

  const endDrag = () => {
    if (dragStartY.current === null) return;
    const elapsed = Math.max(1, Date.now() - dragStartTime.current);
    const velocity = dragY / elapsed; // px/ms
    dragStartY.current = null;
    setDragging(false);
    if (!preventAccidentalDismiss && (dragY > closeThreshold || (dragY > 72 && velocity > 0.85))) {
      setDragY(0);
      onClose();
    } else {
      setDragY(0);
    }
  };

  const isInteractiveTarget = (target: EventTarget | null) =>
    target instanceof HTMLElement &&
    Boolean(target.closest('button, a, input, textarea, select, [role="button"]'));

  const handleBackdropClick = () => {
    if (preventAccidentalDismiss) {
      (document.activeElement as HTMLElement | null)?.blur?.();
      return;
    }
    onClose();
  };

  return (
    <AnimatePresence>
      {open && (
        <div
          style={{
            position: 'fixed',
            inset: 0,
            zIndex: 80,
            display: 'flex',
            flexDirection: 'column',
            justifyContent: 'flex-end',
          }}
        >
          {/* Scrim backdrop */}
          <motion.div
            initial={{ opacity: 0 }}
            animate={{ opacity: Math.max(0, 1 - dragY / 380) }}
            exit={{ opacity: 0 }}
            transition={{ duration: 0.2 }}
            onClick={handleBackdropClick}
            style={{
              position: 'absolute',
              inset: 0,
              background: 'var(--scrim)',
              backdropFilter: 'blur(4px)',
              WebkitBackdropFilter: 'blur(4px)',
            }}
          />

          {/* Liquid Glass Sheet */}
          <motion.div
            initial={{ y: '100%' }}
            animate={{ y: dragY }}
            exit={{ y: '100%' }}
            transition={
              dragging
                ? { duration: 0 }
                : { type: 'spring', stiffness: 420, damping: 38, mass: 0.9 }
            }
            className="glass-heavy"
            style={{
              position: 'relative',
              zIndex: 1,
              width: '100%',
              maxWidth: 540,
              margin: '0 auto',
              height,
              maxHeight: 'calc(100dvh - max(var(--sat), 12px) - 8px)',
              borderTopLeftRadius: 'var(--radius-sheet)',
              borderTopRightRadius: 'var(--radius-sheet)',
              borderBottomLeftRadius: 0,
              borderBottomRightRadius: 0,
              borderBottom: 'none',
              display: 'flex',
              flexDirection: 'column',
              overflow: 'hidden',
            }}
          >
            {/* Grabber & Header (strict drag zone) */}
            <div
              onTouchStart={(e) => {
                if (isInteractiveTarget(e.target)) return;
                startDrag(e.touches[0].clientY);
              }}
              onTouchMove={(e) => {
                if (dragStartY.current === null) return;
                moveDrag(e.touches[0].clientY);
              }}
              onTouchEnd={endDrag}
              onTouchCancel={endDrag}
              onMouseDown={(e) => {
                if (isInteractiveTarget(e.target)) return;
                startDrag(e.clientY);
                const onMove = (ev: MouseEvent) => moveDrag(ev.clientY);
                const onUp = () => {
                  endDrag();
                  window.removeEventListener('mousemove', onMove);
                  window.removeEventListener('mouseup', onUp);
                };
                window.addEventListener('mousemove', onMove);
                window.addEventListener('mouseup', onUp);
              }}
              style={{
                paddingTop: 10,
                paddingBottom: title || leftAction || rightAction ? 10 : 6,
                paddingLeft: 16,
                paddingRight: 16,
                borderBottom: title ? '1px solid var(--divider)' : 'none',
                flexShrink: 0,
                cursor: preventAccidentalDismiss ? 'default' : 'grab',
                touchAction: 'none',
              }}
            >
              <div
                style={{
                  width: 38,
                  height: 4.5,
                  borderRadius: 999,
                  background: 'var(--border-strong)',
                  opacity: preventAccidentalDismiss ? 0.45 : 1,
                  margin: '0 auto 10px',
                }}
              />
              {(title || leftAction || rightAction) && (
                <div
                  style={{
                    display: 'grid',
                    gridTemplateColumns: '1fr auto 1fr',
                    alignItems: 'center',
                    gap: 8,
                    minHeight: 34,
                  }}
                >
                  <div style={{ justifySelf: 'start' }}>{leftAction}</div>
                  <div
                    style={{
                      fontSize: 16.5,
                      fontWeight: 660,
                      letterSpacing: '-0.015em',
                      color: 'var(--text-primary)',
                      textAlign: 'center',
                      whiteSpace: 'nowrap',
                      overflow: 'hidden',
                      textOverflow: 'ellipsis',
                      minWidth: 0,
                    }}
                  >
                    {title}
                  </div>
                  <div style={{ justifySelf: 'end' }}>{rightAction}</div>
                </div>
              )}
            </div>

            {/* Scrollable Body (completely decoupled from dismiss gestures) */}
            <div
              ref={scrollRef}
              className="scroll-pane"
              style={{
                padding: '14px 16px calc(var(--sab) + 28px)',
              }}
            >
              {children}
            </div>
          </motion.div>
        </div>
      )}
    </AnimatePresence>
  );
}
