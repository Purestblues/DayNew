import { AnimatePresence, motion } from 'framer-motion';

interface ConfirmDialogProps {
  open: boolean;
  title: string;
  description: string;
  confirmLabel?: string;
  cancelLabel?: string;
  danger?: boolean;
  onConfirm: () => void;
  onCancel: () => void;
}

export function ConfirmDialog({
  open,
  title,
  description,
  confirmLabel = '确认',
  cancelLabel = '取消',
  danger = false,
  onConfirm,
  onCancel,
}: ConfirmDialogProps) {
  return (
    <AnimatePresence>
      {open && (
        <div
          style={{
            position: 'fixed',
            inset: 0,
            zIndex: 120,
            display: 'flex',
            alignItems: 'center',
            justifyContent: 'center',
            padding: 24,
          }}
        >
          <motion.div
            initial={{ opacity: 0 }}
            animate={{ opacity: 1 }}
            exit={{ opacity: 0 }}
            transition={{ duration: 0.16 }}
            onClick={onCancel}
            style={{
              position: 'absolute',
              inset: 0,
              background: 'var(--scrim)',
              backdropFilter: 'blur(4px)',
              WebkitBackdropFilter: 'blur(4px)',
            }}
          />
          <motion.div
            initial={{ opacity: 0, scale: 0.92 }}
            animate={{ opacity: 1, scale: 1 }}
            exit={{ opacity: 0, scale: 0.94 }}
            transition={{ type: 'spring', stiffness: 480, damping: 34 }}
            className="glass-heavy"
            style={{
              position: 'relative',
              zIndex: 1,
              width: '100%',
              maxWidth: 300,
              borderRadius: 22,
              overflow: 'hidden',
              textAlign: 'center',
            }}
          >
            <div style={{ padding: '20px 18px 16px' }}>
              <div style={{ fontSize: 16.5, fontWeight: 670, color: 'var(--text-primary)', marginBottom: 6 }}>
                {title}
              </div>
              <div style={{ fontSize: 13.5, lineHeight: 1.5, color: 'var(--text-secondary)' }}>
                {description}
              </div>
            </div>
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: '1fr 1fr',
                borderTop: '1px solid var(--divider)',
              }}
            >
              <button
                onClick={onCancel}
                style={{
                  height: 46,
                  fontSize: 15.5,
                  fontWeight: 520,
                  color: 'var(--text-secondary)',
                  borderRight: '1px solid var(--divider)',
                }}
              >
                {cancelLabel}
              </button>
              <button
                onClick={onConfirm}
                style={{
                  height: 46,
                  fontSize: 15.5,
                  fontWeight: 660,
                  color: danger ? 'var(--danger)' : 'var(--accent)',
                }}
              >
                {confirmLabel}
              </button>
            </div>
          </motion.div>
        </div>
      )}
    </AnimatePresence>
  );
}
