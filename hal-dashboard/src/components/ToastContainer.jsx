import { useToasts } from '../hooks/useToast';
import { X, CheckCircle, AlertTriangle, XCircle, Loader2 } from 'lucide-react';

const CFG = {
  success: {
    bar:  'bg-green-500',
    icon: CheckCircle,
    iconCls: 'text-green-500',
    bg:   'bg-white dark:bg-gray-800',
    border: 'border-green-200 dark:border-green-700',
  },
  error: {
    bar:  'bg-red-500',
    icon: XCircle,
    iconCls: 'text-red-500',
    bg:   'bg-white dark:bg-gray-800',
    border: 'border-red-200 dark:border-red-700',
  },
  warning: {
    bar:  'bg-amber-400',
    icon: AlertTriangle,
    iconCls: 'text-amber-500',
    bg:   'bg-white dark:bg-gray-800',
    border: 'border-amber-200 dark:border-amber-700',
  },
  loading: {
    bar:  'bg-blue-500',
    icon: Loader2,
    iconCls: 'text-blue-500 animate-spin',
    bg:   'bg-white dark:bg-gray-800',
    border: 'border-blue-200 dark:border-blue-700',
  },
};

function Toast({ id, message, type, dismiss }) {
  const cfg = CFG[type] || CFG.success;
  const Icon = cfg.icon;

  return (
    <div className={`
      relative flex items-start gap-3 w-80 rounded-xl border shadow-lg overflow-hidden
      animate-slide-in
      ${cfg.bg} ${cfg.border}
    `}>
      {/* left color bar */}
      <div className={`absolute left-0 top-0 bottom-0 w-1 ${cfg.bar}`} />

      <div className="flex items-start gap-3 px-4 py-3 pl-5 w-full">
        <Icon size={18} className={`flex-shrink-0 mt-0.5 ${cfg.iconCls}`} />
        <p className="flex-1 text-sm text-gray-800 dark:text-gray-100 leading-snug">{message}</p>
        <button
          onClick={() => dismiss(id)}
          className="flex-shrink-0 text-gray-400 hover:text-gray-600 dark:hover:text-gray-200 transition-colors mt-0.5">
          <X size={14} />
        </button>
      </div>
    </div>
  );
}

export default function ToastContainer() {
  const { toasts, dismiss } = useToasts();

  return (
    <div className="fixed top-4 right-4 z-[200] flex flex-col gap-2 pointer-events-none">
      {toasts.map(t => (
        <div key={t.id} className="pointer-events-auto">
          <Toast {...t} dismiss={dismiss} />
        </div>
      ))}
    </div>
  );
}
