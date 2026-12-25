import { AnimatePresence, motion } from 'framer-motion';
import { Undo2 } from 'lucide-react';
import { hapticTap } from '../../utils/haptics';

interface UndoToastProps {
  message: string | null;
  canUndo: boolean;
  onUndo: () => void;
  onDismiss: () => void;
}

export function UndoToast({ message, canUndo, onUndo, onDismiss }: UndoToastProps) {
  return (
    <div
      style={{
        position: 'fixed',
        left: 16,
        right: 16,
        bottom: 'calc(var(--dock-height) + var(--dock-bottom-gap) + 14px)',
        zIndex: 60,
        display: 'flex',
        justifyContent: 'center',
        pointerEvents: 'none',
      }}
    >
      <AnimatePresence>
        {message && (
          <motion.div
            key={message}
            initial={{ opacity: 0, y: 18, scale: 0.94 }}
            animate={{ opacity: 1, y: 0, scale: 1 }}
            exit={{ opacity: 0, y: 12, scale: 0.95 }}
            transition={{ type: 'spring', stiffness: 460, damping: 34 }}
            style={{
              pointerEvents: 'auto',
              maxWidth: '100%',
              display: 'inline-flex',
              alignItems: 'center',
              gap: 10,
              padding: '9px 9px 9px 15px',
              borderRadius: 9999,
              background: 'var(--island-bg)',
              color: 'var(--island-text)',
              border: '1px solid var(--island-border)',
              backdropFilter: 'saturate(180%) blur(24px)',
              WebkitBackdropFilter: 'saturate(180%) blur(24px)',
              boxShadow: '0 14px 32px -10px rgba(0,0,0,0.45)',
            }}
          >
            <span
              onClick={onDismiss}
              style={{
                fontSize: 13.5,
                fontWeight: 540,
                whiteSpace: 'nowrap',
                overflow: 'hidden',
                textOverflow: 'ellipsis',
              }}
            >
              {message}
            </span>
            {canUndo && (
              <button
                onClick={() => {
                  hapticTap();
                  onUndo();
                }}
                style={{
                  display: 'inline-flex',
                  alignItems: 'center',
                  gap: 4,
                  padding: '5px 11px',
                  borderRadius: 9999,
                  background: 'rgba(120, 160, 240, 0.25)',
                  color: '#A9C4FA',
                  fontSize: 13,
                  fontWeight: 620,
                  flexShrink: 0,
                  whiteSpace: 'nowrap',
                }}
              >
                <Undo2 size={13} />
                撤销
              </button>
            )}
          </motion.div>
        )}
      </AnimatePresence>
    </div>
  );
}
