import { createContext, useContext, useState, useCallback, useRef } from 'react';

// ── Context ───────────────────────────────────────────────────────────────────
const ToastCtx = createContext(null);

let _nextId = 1;

export function ToastProvider({ children }) {
  const [toasts, setToasts] = useState([]);
  const timers = useRef({});

  const dismiss = useCallback((id) => {
    clearTimeout(timers.current[id]);
    delete timers.current[id];
    setToasts(prev => prev.filter(t => t.id !== id));
  }, []);

  const add = useCallback((message, type = 'success', duration = 4000) => {
    const id = _nextId++;
    setToasts(prev => [...prev, { id, message, type, exiting: false }]);

    if (duration > 0) {
      timers.current[id] = setTimeout(() => dismiss(id), duration);
    }
    return id;
  }, [dismiss]);

  const toast = {
    success: (msg, dur)  => add(msg, 'success', dur),
    error:   (msg, dur)  => add(msg, 'error',   dur),
    warning: (msg, dur)  => add(msg, 'warning', dur),
    loading: (msg)       => add(msg, 'loading', 0),   // stays until dismissed
    dismiss,
  };

  return (
    <ToastCtx.Provider value={{ toasts, toast, dismiss }}>
      {children}
    </ToastCtx.Provider>
  );
}

export function useToast() {
  const ctx = useContext(ToastCtx);
  if (!ctx) throw new Error('useToast must be used inside <ToastProvider>');
  return ctx.toast;
}

export function useToasts() {
  const ctx = useContext(ToastCtx);
  if (!ctx) throw new Error('useToasts must be used inside <ToastProvider>');
  return { toasts: ctx.toasts, dismiss: ctx.dismiss };
}
