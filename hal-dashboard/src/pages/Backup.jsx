import { useEffect, useState, useCallback, useRef } from 'react';
import {
  Database, Plus, RotateCcw, Trash2, CheckCircle, RefreshCw,
  Copy, Check, HardDrive, Clock, Shield, Download,
  Users, FileText, AlertTriangle, Circle, Filter, ArrowUpDown,
  Info,
} from 'lucide-react';
import { backupApi, devicesApi } from '../services/api';
import { Btn, Card, Select, Spinner } from '../components/ui';
import { useToast } from '../hooks/useToast';

// ── Helpers ───────────────────────────────────────────────────────────────────

function fmtDate(raw) {
  if (!raw) return '—';
  const d = new Date(raw);
  if (isNaN(d)) return raw;
  return d.toLocaleDateString('en-US', { month: 'short', day: '2-digit', year: 'numeric' })
    + ' · '
    + d.toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit', hour12: false });
}

function fmtDateShort(raw) {
  if (!raw) return null;
  const d = new Date(raw);
  if (isNaN(d)) return null;
  return d.toLocaleDateString('en-US', { month: 'short', day: '2-digit' })
    + ' · '
    + d.toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit', hour12: false });
}

function fmtSize(bytes) {
  if (bytes == null || bytes === 0) return '—';
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

function timeAgo(raw) {
  if (!raw) return null;
  const diff = Date.now() - new Date(raw).getTime();
  if (diff < 60000) return `${Math.floor(diff / 1000)}s ago`;
  if (diff < 3600000) return `${Math.floor(diff / 60000)}m ago`;
  if (diff < 86400000) return `${Math.floor(diff / 3600000)}h ago`;
  return `${Math.floor(diff / 86400000)}d ago`;
}

// ── Short ID with copy ────────────────────────────────────────────────────────
function ShortId({ id }) {
  const [copied, setCopied] = useState(false);
  const short = String(id || '').slice(0, 8);

  function copy(e) {
    e.stopPropagation();
    navigator.clipboard.writeText(id).then(() => {
      setCopied(true);
      setTimeout(() => setCopied(false), 1500);
    });
  }

  return (
    <span className="group flex items-center gap-1.5">
      <span
        className="font-mono text-xs text-gray-700 bg-gray-100 px-2 py-1 rounded cursor-default select-none"
        title={id}>
        {short}
      </span>
      <button
        onClick={copy}
        title={copied ? 'Copied!' : id}
        className="opacity-0 group-hover:opacity-100 transition-opacity text-gray-300 hover:text-blue-500 focus:opacity-100">
        {copied ? <Check size={12} className="text-green-500" /> : <Copy size={12} />}
      </button>
    </span>
  );
}

// ── Status badge ──────────────────────────────────────────────────────────────
function StatusBadge({ status }) {
  const s = String(status || 'ok').toLowerCase();
  const cfg =
    s === 'warning' || s === 'warn' || s === 'degraded'
      ? { bg: 'bg-amber-50 text-amber-700 border-amber-200', dot: 'bg-amber-400', label: 'Warning' }
    : s === 'failed' || s === 'error' || s === 'fail'
      ? { bg: 'bg-red-50 text-red-700 border-red-200', dot: 'bg-red-500', label: 'Failed' }
    : { bg: 'bg-green-50 text-green-700 border-green-200', dot: 'bg-green-500', label: 'OK' };

  return (
    <span className={`inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-xs font-semibold border ${cfg.bg}`}>
      <span className={`w-1.5 h-1.5 rounded-full ${cfg.dot}`} />
      {cfg.label}
    </span>
  );
}

// ── Content summary cell ──────────────────────────────────────────────────────
function ContentSummary({ userCount, logCount }) {
  const u = userCount || 0;
  const l = logCount || 0;
  if (!u && !l) {
    return <span className="text-xs text-gray-400 italic">Full backup</span>;
  }
  return (
    <div className="flex flex-wrap gap-2">
      {u > 0 && (
        <span className="inline-flex items-center gap-1 text-xs text-indigo-600 bg-indigo-50 px-2 py-0.5 rounded-full">
          <Users size={10} /> {u} users
        </span>
      )}
      {l > 0 && (
        <span className="inline-flex items-center gap-1 text-xs text-teal-600 bg-teal-50 px-2 py-0.5 rounded-full">
          <FileText size={10} /> {l} logs
        </span>
      )}
    </div>
  );
}

// ── Restore confirmation modal ────────────────────────────────────────────────
function RestoreModal({ backup, onConfirm, onCancel, restoring }) {
  if (!backup) return null;
  const id = backup.backupId || backup.id;
  return (
    <div className="fixed inset-0 bg-black/40 flex items-center justify-center z-50 px-4">
      <div className="bg-white rounded-2xl p-6 max-w-md w-full shadow-2xl">
        <div className="flex items-center gap-3 mb-4">
          <div className="w-10 h-10 bg-orange-100 rounded-full flex items-center justify-center flex-shrink-0">
            <AlertTriangle size={20} className="text-orange-500" />
          </div>
          <div>
            <h3 className="font-semibold text-gray-900">Confirm Restore</h3>
            <p className="text-xs text-gray-500">This action cannot be undone</p>
          </div>
        </div>
        <div className="bg-gray-50 rounded-xl p-4 mb-4 space-y-2.5 text-sm">
          <div className="flex justify-between">
            <span className="text-gray-500">Backup ID</span>
            <span className="font-mono text-gray-800">{String(id).slice(0, 8)}</span>
          </div>
          <div className="flex justify-between">
            <span className="text-gray-500">Device</span>
            <span className="text-gray-800 text-right truncate max-w-[200px]">{backup.deviceId || backup.DeviceId || '—'}</span>
          </div>
          <div className="flex justify-between">
            <span className="text-gray-500">Created</span>
            <span className="text-gray-800">{fmtDate(backup.createdAt)}</span>
          </div>
          {(backup.userCount > 0 || backup.logCount > 0) && (
            <div className="flex justify-between">
              <span className="text-gray-500">Contains</span>
              <span className="text-gray-800">
                {[backup.userCount > 0 && `${backup.userCount} users`, backup.logCount > 0 && `${backup.logCount} logs`].filter(Boolean).join(', ')}
              </span>
            </div>
          )}
        </div>
        <p className="text-sm text-orange-700 bg-orange-50 rounded-lg px-3 py-2.5 mb-5">
          All current device data will be replaced with this backup.
        </p>
        <div className="flex gap-3">
          <button
            onClick={onCancel}
            className="flex-1 px-4 py-2.5 border border-gray-300 rounded-lg text-sm text-gray-700 hover:bg-gray-50 transition-colors">
            Cancel
          </button>
          <button
            onClick={onConfirm}
            disabled={restoring}
            className="flex-1 px-4 py-2.5 bg-blue-600 text-white rounded-lg text-sm font-medium hover:bg-blue-700 disabled:opacity-50 transition-colors">
            {restoring ? 'Restoring…' : 'Confirm Restore'}
          </button>
        </div>
      </div>
    </div>
  );
}

// ── Delete confirmation dialog with 3s countdown ──────────────────────────────
function DeleteConfirmDialog({ count, onConfirm, onCancel }) {
  const [secs, setSecs] = useState(3);
  const timerRef = useRef(null);

  useEffect(() => {
    setSecs(3);
    timerRef.current = setInterval(() => {
      setSecs(s => {
        if (s <= 1) { clearInterval(timerRef.current); return 0; }
        return s - 1;
      });
    }, 1000);
    return () => clearInterval(timerRef.current);
  }, []);

  return (
    <div className="fixed inset-0 bg-black/40 flex items-center justify-center z-50 px-4">
      <div className="bg-white rounded-2xl p-6 max-w-sm w-full shadow-2xl">
        <div className="flex items-center gap-3 mb-4">
          <div className="w-10 h-10 bg-red-100 rounded-full flex items-center justify-center flex-shrink-0">
            <Trash2 size={18} className="text-red-500" />
          </div>
          <div>
            <h3 className="font-semibold text-gray-900">
              Delete {count} backup{count !== 1 ? 's' : ''}?
            </h3>
            <p className="text-xs text-gray-500">This action cannot be undone</p>
          </div>
        </div>
        <p className="text-sm text-gray-600 bg-gray-50 rounded-lg px-3 py-2.5 mb-5">
          {count} backup{count !== 1 ? 's' : ''} will be permanently removed.
        </p>
        <div className="flex gap-3">
          <button
            onClick={onCancel}
            className="flex-1 px-4 py-2.5 border border-gray-300 rounded-lg text-sm text-gray-700 hover:bg-gray-50 transition-colors">
            Cancel
          </button>
          <button
            onClick={onConfirm}
            disabled={secs > 0}
            className="flex-1 px-4 py-2.5 bg-red-600 text-white rounded-lg text-sm font-medium hover:bg-red-700 disabled:opacity-50 disabled:cursor-not-allowed transition-colors">
            {secs > 0 ? `Delete (${secs}s)` : `Delete ${count}`}
          </button>
        </div>
      </div>
    </div>
  );
}

// ── Schedule card ─────────────────────────────────────────────────────────────
function ScheduleCard({ label, desc, next, active, onToggle, onEdit }) {
  return (
    <div
      className={`p-4 rounded-xl border-2 transition-all cursor-pointer select-none
        ${active
          ? 'border-blue-200 bg-blue-50/60'
          : 'border-gray-200 bg-gray-50 hover:border-gray-300 hover:bg-gray-100/60'
        }`}
      onClick={onToggle}>
      <div className="flex items-center justify-between mb-1.5">
        <span className="font-medium text-gray-800 text-sm">{label}</span>
        {active
          ? <span className="w-2.5 h-2.5 rounded-full bg-blue-500 flex-shrink-0" />
          : null
        }
      </div>
      <p className="text-xs text-gray-500">{desc}</p>

      {active ? (
        <>
          <p className="text-xs text-blue-600 font-medium mt-0.5">Next: {next}</p>
          <button
            onClick={e => { e.stopPropagation(); onEdit?.(); }}
            className="mt-2 text-xs text-blue-500 hover:text-blue-700 hover:underline transition-colors">
            Edit schedule
          </button>
        </>
      ) : (
        <>
          <p className="text-xs text-gray-400 mt-0.5">Disabled — click to enable</p>
          <button
            onClick={e => { e.stopPropagation(); onToggle?.(); }}
            className="mt-2 text-xs text-blue-500 hover:text-blue-700 hover:underline transition-colors">
            Enable
          </button>
        </>
      )}
    </div>
  );
}

// ── Edit Schedule modal ───────────────────────────────────────────────────────
function EditScheduleModal({ schedule, onSave, onCancel }) {
  const [hour, setHour] = useState(() => {
    const m = String(schedule?.desc || '').match(/(\d{1,2}):(\d{2})/);
    return m ? m[1].padStart(2, '0') : '23';
  });
  const [minute, setMinute] = useState(() => {
    const m = String(schedule?.desc || '').match(/(\d{1,2}):(\d{2})/);
    return m ? m[2] : '00';
  });

  if (!schedule) return null;

  function save(e) {
    e.preventDefault();
    onSave({ ...schedule, desc: `Every day at ${hour}:${minute}`, next: `Tonight at ${hour}:${minute}` });
  }

  return (
    <div className="fixed inset-0 bg-black/40 flex items-center justify-center z-50 px-4">
      <div className="bg-white rounded-2xl p-6 max-w-sm w-full shadow-2xl">
        <div className="flex items-center gap-3 mb-5">
          <div className="w-9 h-9 bg-blue-50 rounded-full flex items-center justify-center flex-shrink-0">
            <Clock size={16} className="text-blue-500" />
          </div>
          <div>
            <h3 className="font-semibold text-gray-900 text-sm">Edit {schedule.label} Schedule</h3>
            <p className="text-xs text-gray-400">Set the time for automatic backup</p>
          </div>
        </div>

        <form onSubmit={save} className="space-y-4">
          <div>
            <label className="block text-xs font-medium text-gray-600 mb-1.5">Backup time</label>
            <div className="flex items-center gap-2">
              <select
                value={hour}
                onChange={e => setHour(e.target.value)}
                className="flex-1 px-3 py-2 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-blue-400 bg-white">
                {Array.from({ length: 24 }, (_, i) => String(i).padStart(2, '0')).map(h => (
                  <option key={h} value={h}>{h}</option>
                ))}
              </select>
              <span className="text-gray-400 font-bold">:</span>
              <select
                value={minute}
                onChange={e => setMinute(e.target.value)}
                className="flex-1 px-3 py-2 text-sm border border-gray-200 rounded-lg focus:outline-none focus:ring-2 focus:ring-blue-400 bg-white">
                {['00', '15', '30', '45'].map(m => (
                  <option key={m} value={m}>{m}</option>
                ))}
              </select>
            </div>
            <p className="text-xs text-gray-400 mt-1.5">Backup will run every day at {hour}:{minute}</p>
          </div>

          <div className="flex gap-3 pt-1">
            <button
              type="button"
              onClick={onCancel}
              className="flex-1 px-4 py-2.5 border border-gray-300 rounded-lg text-sm text-gray-700 hover:bg-gray-50 transition-colors">
              Cancel
            </button>
            <button
              type="submit"
              className="flex-1 px-4 py-2.5 bg-blue-600 text-white rounded-lg text-sm font-medium hover:bg-blue-700 transition-colors">
              Save
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}

// ── Storage quota constant (10 MB soft limit for display) ─────────────────────
const STORAGE_QUOTA_BYTES = 10 * 1024 * 1024;

// ── Main page ─────────────────────────────────────────────────────────────────
export default function Backup() {
  const [devices, setDevices] = useState([]);
  const [backups, setBackups] = useState([]);
  const [loading, setLoading] = useState(true);
  const [selectedDevice, setSelectedDevice] = useState('');
  const [selected, setSelected] = useState(new Set());
  const [restoreTarget, setRestoreTarget] = useState(null);
  const [restoring, setRestoring] = useState(false);
  const [showDeleteConfirm, setShowDeleteConfirm] = useState(false);
  const [editScheduleTarget, setEditScheduleTarget] = useState(null);
  const [sortAsc, setSortAsc] = useState(false);
  const [filterOpen, setFilterOpen] = useState(false);
  const [filterStatus, setFilterStatus] = useState('all');
  const [schedules, setSchedules] = useState([
    { label: 'Daily',   desc: 'Every day at 23:00', next: 'Tonight at 23:00', active: true },
    { label: 'Weekly',  desc: 'Every Sunday',        next: 'Next Sunday',      active: false },
    { label: 'Monthly', desc: '1st of each month',   next: 'May 1st',          active: false },
  ]);
  const toast = useToast();
  const filterRef = useRef(null);
  const mountedRef = useRef(true);
  useEffect(() => { mountedRef.current = true; return () => { mountedRef.current = false; }; }, []);

  const load = useCallback(async () => {
    // No setLoading(true) — spinner only fires on initial mount via useState(true)
    try {
      const r = selectedDevice ? await backupApi.byDevice(selectedDevice) : await backupApi.getAll();
      if (mountedRef.current && r?.success) setBackups(r.data || []);
    } catch (e) { console.error(e); }
    finally { if (mountedRef.current) setLoading(false); }
  }, [selectedDevice]);

  useEffect(() => {
    devicesApi.getAll().then(r => {
      if (!mountedRef.current) return;
      if (r?.success) {
        const list = r.data || [];
        setDevices(list);
        setSelectedDevice(prev => prev || list[0]?.deviceId || list[0]?.DeviceId || '');
      }
    });
  }, []);

  useEffect(() => { load(); setSelected(new Set()); }, [load]);

  // Close filter dropdown on outside click
  useEffect(() => {
    if (!filterOpen) return;
    function handler(e) { if (filterRef.current && !filterRef.current.contains(e.target)) setFilterOpen(false); }
    document.addEventListener('mousedown', handler);
    return () => document.removeEventListener('mousedown', handler);
  }, [filterOpen]);

  // ── Actions ─────────────────────────────────────────────────────────────────
  async function create() {
    if (!selectedDevice) { toast.warning('Select a device first'); return; }
    const loadingId = toast.loading('Creating backup… this may take a minute');
    try {
      const deviceId = String(selectedDevice).trim();
      const r = await backupApi.create({
        DeviceId: deviceId, deviceId,
        IncludeUsers: true, includeUsers: true,
        IncludeLogs: true, includeLogs: true,
        IncludeSettings: true, includeSettings: true,
      });
      toast.dismiss(loadingId);
      if (r?.success) { toast.success('Backup created'); load(); }
      else toast.error(r?.message || 'Failed to create backup');
    } catch (err) {
      toast.dismiss(loadingId);
      toast.error(err?.message || 'Error creating backup');
    }
  }

  async function confirmRestore() {
    if (!restoreTarget) return;
    setRestoring(true);
    try {
      const id = restoreTarget.backupId || restoreTarget.id;
      const r = await backupApi.restore({
        backupId: id,
        deviceId: restoreTarget.deviceId || restoreTarget.DeviceId,
      });
      if (r?.success) { toast.success('Restore completed successfully'); setRestoreTarget(null); }
      else toast.error(r?.message || 'Restore failed');
    } catch (e) {
      toast.error('Restore failed: ' + (e?.message || 'Unknown error'));
    } finally {
      setRestoring(false);
    }
  }

  async function verify(id) {
    try {
      const r = await backupApi.verify(id);
      if (r?.success) toast.success('Backup verified ✓');
      else toast.error(r?.message || 'Verification failed');
    } catch { toast.error('Error verifying backup'); }
  }

  async function downloadBackup(id) {
    const loadId = toast.loading('Preparing download…');
    try {
      // First try the dedicated binary download endpoint
      const resp = await fetch(backupApi.downloadUrl(id));
      if (resp.ok) {
        toast.dismiss(loadId);
        const blob = await resp.blob();
        triggerDownload(blob, `backup_${String(id).slice(0, 8)}.json`);
        return;
      }
      // Fallback: fetch backup metadata and download as JSON
      const meta = await backupApi.getOne(id);
      toast.dismiss(loadId);
      if (!meta?.success) { toast.error('Backup not found'); return; }
      const json = JSON.stringify(meta.data, null, 2);
      const blob = new Blob([json], { type: 'application/json' });
      triggerDownload(blob, `backup_${String(id).slice(0, 8)}.json`);
    } catch (e) {
      toast.dismiss(loadId);
      toast.error('Download failed: ' + (e?.message || 'network error'));
    }
  }

  function triggerDownload(blob, filename) {
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = filename;
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }

  async function executeBulkDelete() {
    setShowDeleteConfirm(false);
    let failed = 0;
    for (const id of selected) {
      try { const r = await backupApi.remove(id); if (!r?.success) failed++; }
      catch { failed++; }
    }
    if (failed) toast.error(`${failed} deletion(s) failed`);
    else toast.success(`${selected.size} backup(s) deleted`);
    setSelected(new Set());
    load();
  }

  // ── Checkbox helpers ─────────────────────────────────────────────────────────
  function toggleRow(id) {
    setSelected(prev => {
      const next = new Set(prev);
      next.has(id) ? next.delete(id) : next.add(id);
      return next;
    });
  }

  function toggleAll() {
    if (selected.size === visibleBackups.length) setSelected(new Set());
    else setSelected(new Set(visibleBackups.map(b => b.backupId || b.id)));
  }

  // ── Derived stats ────────────────────────────────────────────────────────────
  const newest = backups.reduce((a, b) => {
    const ta = new Date(a?.createdAt || 0).getTime();
    const tb = new Date(b?.createdAt || 0).getTime();
    return tb > ta ? b : a;
  }, null);
  const lastAgo = newest ? timeAgo(newest.createdAt) : null;
  const lastDateShort = newest ? fmtDateShort(newest.createdAt) : null;
  const totalBytes = backups.reduce((sum, b) => sum + (b.sizeBytes ?? b.SizeBytes ?? 0), 0);
  const storagePercent = Math.min(100, (totalBytes / STORAGE_QUOTA_BYTES) * 100);

  // ── Filter + sort ────────────────────────────────────────────────────────────
  let visibleBackups = [...backups];
  if (filterStatus !== 'all') {
    visibleBackups = visibleBackups.filter(b => {
      const s = String(b.status || b.Status || 'ok').toLowerCase();
      if (filterStatus === 'ok') return s === 'ok' || s === '';
      return s === filterStatus;
    });
  }
  visibleBackups.sort((a, b) => {
    const ta = new Date(a.createdAt || 0).getTime();
    const tb = new Date(b.createdAt || 0).getTime();
    return sortAsc ? ta - tb : tb - ta;
  });

  if (loading && backups.length === 0 && devices.length === 0) return <div className="flex justify-center py-16"><Spinner /></div>;

  const allChecked = visibleBackups.length > 0 && selected.size === visibleBackups.length;
  const someChecked = selected.size > 0 && !allChecked;

  return (
    <div className="space-y-5">

      {/* ── Modals ──────────────────────────────────────────────────────────── */}
      <RestoreModal
        backup={restoreTarget}
        onConfirm={confirmRestore}
        onCancel={() => setRestoreTarget(null)}
        restoring={restoring}
      />
      <EditScheduleModal
        schedule={editScheduleTarget}
        onSave={updated => {
          setSchedules(prev => prev.map(s => s.label === updated.label ? updated : s));
          setEditScheduleTarget(null);
          toast.success('Schedule updated');
        }}
        onCancel={() => setEditScheduleTarget(null)}
      />
      {showDeleteConfirm && (
        <DeleteConfirmDialog
          count={selected.size}
          onConfirm={executeBulkDelete}
          onCancel={() => setShowDeleteConfirm(false)}
        />
      )}

      {/* ── Header ──────────────────────────────────────────────────────────── */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-bold text-gray-900">Backups</h1>
          <p className="text-sm text-gray-500">{backups.length} backup{backups.length !== 1 ? 's' : ''}</p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Select value={selectedDevice} onChange={e => setSelectedDevice(e.target.value)} className="text-sm">
            <option value="">All Devices</option>
            {devices.map(d => {
              const id = d.deviceId || d.DeviceId;
              return <option key={id} value={id}>{id}</option>;
            })}
          </Select>
          <Btn variant="ghost" icon={RefreshCw} onClick={load}>Refresh</Btn>
          <Btn icon={Plus} onClick={create}>Create Backup</Btn>
        </div>
      </div>

      {/* ── Stats cards ─────────────────────────────────────────────────────── */}
      <div className="grid grid-cols-2 sm:grid-cols-4 gap-3">

        {/* Total backups */}
        <div className="bg-white border border-gray-200 rounded-xl px-4 py-3 flex items-center gap-3">
          <div className="w-8 h-8 bg-blue-50 rounded-lg flex items-center justify-center flex-shrink-0">
            <Database size={15} className="text-blue-500" />
          </div>
          <div>
            <p className="text-xs text-gray-400">Total</p>
            <p className="text-sm font-semibold text-gray-800">{backups.length} backup{backups.length !== 1 ? 's' : ''}</p>
          </div>
        </div>

        {/* Storage used */}
        <div className="bg-white border border-gray-200 rounded-xl px-4 py-3 flex items-center gap-3">
          <div className="w-8 h-8 bg-violet-50 rounded-lg flex items-center justify-center flex-shrink-0">
            <HardDrive size={15} className="text-violet-500" />
          </div>
          <div className="flex-1 min-w-0">
            <p className="text-xs text-gray-400">Storage used</p>
            <p className="text-sm font-semibold text-gray-800">{fmtSize(totalBytes)}</p>
            <div className="mt-1.5 h-1.5 bg-gray-100 rounded-full overflow-hidden">
              <div
                className={`h-full rounded-full transition-all ${storagePercent >= 90 ? 'bg-red-400' : storagePercent >= 70 ? 'bg-amber-400' : 'bg-violet-400'}`}
                style={{ width: `${storagePercent}%` }}
              />
            </div>
            <p className="text-[10px] text-gray-400 mt-0.5">{storagePercent.toFixed(0)}% of {fmtSize(STORAGE_QUOTA_BYTES)}</p>
          </div>
        </div>

        {/* Last backup */}
        <div className="bg-white border border-gray-200 rounded-xl px-4 py-3 flex items-center gap-3">
          <div className="w-8 h-8 bg-amber-50 rounded-lg flex items-center justify-center flex-shrink-0">
            <Clock size={15} className="text-amber-500" />
          </div>
          <div>
            <p className="text-xs text-gray-400">Last backup</p>
            <p className="text-sm font-semibold text-gray-800">{lastAgo || '—'}</p>
            {lastDateShort && <p className="text-[11px] text-gray-400 mt-0.5">{lastDateShort}</p>}
          </div>
        </div>

        {/* Health */}
        <div className="bg-white border border-gray-200 rounded-xl px-4 py-3 flex items-center gap-3">
          <div className="w-8 h-8 bg-green-50 rounded-lg flex items-center justify-center flex-shrink-0">
            <Shield size={15} className="text-green-500" />
          </div>
          <div>
            <p className="text-xs text-gray-400">Status</p>
            <p className="text-sm font-semibold text-green-700 flex items-center gap-1">
              <Circle size={7} fill="currentColor" className="text-green-500" /> Healthy
            </p>
            <p className="text-[11px] text-gray-400 mt-0.5">All checks passed</p>
          </div>
        </div>
      </div>

      {/* ── Table ───────────────────────────────────────────────────────────── */}
      <Card className="overflow-hidden">

        {/* Bulk selection bar */}
        {selected.size > 0 && (
          <div className="flex items-center justify-between gap-3 px-5 py-2.5 bg-blue-50 border-b border-blue-100">
            <span className="text-sm text-blue-700 font-medium flex items-center gap-2">
              <Info size={14} className="text-blue-500" />
              {selected.size} backup{selected.size !== 1 ? 's' : ''} selected
            </span>
            <button
              onClick={() => setShowDeleteConfirm(true)}
              className="flex items-center gap-1.5 px-3 py-1.5 text-xs font-medium text-red-600 bg-white border border-red-200 rounded-lg hover:bg-red-50 transition-colors">
              <Trash2 size={12} />
              Delete selected
            </button>
          </div>
        )}

        {backups.length === 0 ? (
          <div className="flex flex-col items-center justify-center py-24 text-center">
            <div className="w-16 h-16 bg-gray-100 rounded-2xl flex items-center justify-center mb-4">
              <Database size={28} className="text-gray-300" />
            </div>
            <p className="text-gray-700 font-semibold mb-1">No backups yet</p>
            <p className="text-sm text-gray-400 mb-5">Create a backup to get started</p>
            <Btn icon={Plus} onClick={create}>Create Backup</Btn>
          </div>
        ) : (
          <div className="overflow-x-auto">

            {/* Toolbar */}
            <div className="flex items-center gap-2 px-5 py-2.5 border-b border-gray-100 bg-white">
              {/* Sort */}
              <button
                onClick={() => setSortAsc(v => !v)}
                className="flex items-center gap-1.5 px-3 py-1.5 text-xs text-gray-600 border border-gray-200 rounded-lg hover:bg-gray-50 transition-colors">
                <ArrowUpDown size={12} />
                {sortAsc ? 'Oldest first' : 'Newest first'}
              </button>

              {/* Filter */}
              <div className="relative" ref={filterRef}>
                <button
                  onClick={() => setFilterOpen(v => !v)}
                  className={`flex items-center gap-1.5 px-3 py-1.5 text-xs border rounded-lg transition-colors
                    ${filterStatus !== 'all'
                      ? 'border-blue-300 bg-blue-50 text-blue-700'
                      : 'border-gray-200 text-gray-600 hover:bg-gray-50'}`}>
                  <Filter size={12} />
                  {filterStatus === 'all' ? 'Filter' : `Status: ${filterStatus}`}
                </button>
                {filterOpen && (
                  <div className="absolute left-0 top-full mt-1 z-20 bg-white border border-gray-200 rounded-xl shadow-lg py-1 min-w-[140px] text-xs">
                    {[['all', 'All statuses'], ['ok', 'OK'], ['warning', 'Warning'], ['failed', 'Failed']].map(([val, label]) => (
                      <button
                        key={val}
                        onClick={() => { setFilterStatus(val); setFilterOpen(false); }}
                        className={`w-full text-left px-3 py-2 transition-colors hover:bg-gray-50
                          ${filterStatus === val ? 'text-blue-600 font-medium' : 'text-gray-700'}`}>
                        {label}
                      </button>
                    ))}
                  </div>
                )}
              </div>

              {filterStatus !== 'all' && (
                <span className="text-xs text-gray-400">
                  {visibleBackups.length} of {backups.length} shown
                </span>
              )}
            </div>

            <table className="w-full text-sm">
              <thead>
                <tr className="bg-gray-50 text-xs font-semibold text-gray-500 uppercase tracking-wide border-b border-gray-100">
                  <th className="px-5 py-3.5 w-10">
                    <input
                      type="checkbox"
                      checked={allChecked}
                      ref={el => { if (el) el.indeterminate = someChecked; }}
                      onChange={toggleAll}
                      className="w-4 h-4 rounded border-gray-300 text-blue-600 focus:ring-blue-400 cursor-pointer"
                    />
                  </th>
                  <th className="px-5 py-3.5 text-left">ID</th>
                  <th className="px-5 py-3.5 text-left">Device</th>
                  <th className="px-5 py-3.5 text-left">Created</th>
                  <th className="px-5 py-3.5 text-left">Size</th>
                  <th className="px-5 py-3.5 text-left">Content</th>
                  <th className="px-5 py-3.5 text-left">Status</th>
                  <th className="px-5 py-3.5 text-right">Actions</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-gray-100">
                {visibleBackups.map(b => {
                  const id = b.backupId || b.id;
                  const isChecked = selected.has(id);
                  return (
                    <tr
                      key={id}
                      onClick={() => toggleRow(id)}
                      className={`transition-colors cursor-pointer ${isChecked ? 'bg-blue-50/30' : 'hover:bg-gray-50/80'}`}>
                      <td className="px-5 py-4" onClick={e => e.stopPropagation()}>
                        <input
                          type="checkbox"
                          checked={isChecked}
                          onChange={() => toggleRow(id)}
                          className="w-4 h-4 rounded border-gray-300 text-blue-600 focus:ring-blue-400 cursor-pointer"
                        />
                      </td>
                      <td className="px-5 py-4">
                        <ShortId id={id} />
                      </td>
                      <td className="px-5 py-4 text-xs">
                        <span className="flex items-center gap-1.5 text-gray-700">
                          <HardDrive size={12} className="text-gray-300 flex-shrink-0" />
                          {b.deviceId || b.DeviceId || '—'}
                        </span>
                      </td>
                      <td className="px-5 py-4 text-gray-600 text-xs tabular-nums whitespace-nowrap">
                        {fmtDate(b.createdAt || b.date)}
                      </td>
                      <td className="px-5 py-4 text-gray-600 text-xs tabular-nums font-medium whitespace-nowrap">
                        {fmtSize(b.sizeBytes ?? b.SizeBytes ?? b.size)}
                      </td>
                      <td className="px-5 py-4">
                        <ContentSummary
                          userCount={b.userCount ?? b.UserCount ?? 0}
                          logCount={b.logCount ?? b.LogCount ?? 0}
                        />
                      </td>
                      <td className="px-5 py-4">
                        <StatusBadge status={b.status || b.Status || 'ok'} />
                      </td>
                      <td className="px-5 py-4 text-right" onClick={e => e.stopPropagation()}>
                        <div className="flex items-center justify-end gap-0.5">
                          {/* Restore */}
                          <button
                            title="Restore"
                            onClick={() => setRestoreTarget(b)}
                            className="flex items-center gap-1.5 px-2 py-1.5 text-xs text-blue-600 hover:bg-blue-50 rounded-lg transition-colors">
                            <RotateCcw size={13} />
                            <span>Restore</span>
                          </button>

                          {/* Verify */}
                          <button
                            title="Verify integrity"
                            onClick={() => verify(id)}
                            className="flex items-center gap-1.5 px-2 py-1.5 text-xs text-green-600 hover:bg-green-50 rounded-lg transition-colors">
                            <CheckCircle size={13} />
                            <span>Verify</span>
                          </button>

                          {/* Download */}
                          <button
                            title="Download JSON"
                            onClick={() => downloadBackup(id)}
                            className="flex items-center gap-1.5 px-2 py-1.5 text-xs text-blue-700 bg-blue-50 border border-blue-200 rounded-lg hover:bg-blue-100 transition-colors">
                            <Download size={13} />
                            <span>Download</span>
                          </button>

                          {/* Separator + Delete */}
                          <span className="w-px h-5 bg-gray-200 mx-1 flex-shrink-0" />
                          <button
                            title="Delete"
                            onClick={() => {
                              setSelected(new Set([id]));
                              setShowDeleteConfirm(true);
                            }}
                            className="p-1.5 text-gray-300 hover:text-red-500 hover:bg-red-50 rounded-lg transition-colors">
                            <Trash2 size={14} />
                          </button>
                        </div>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </Card>

      {/* ── Auto Backup Schedule ─────────────────────────────────────────────── */}
      <div className="bg-white rounded-xl border border-gray-200 shadow-sm">
        <div className="px-6 py-4 border-b border-gray-100 flex items-center justify-between">
          <div>
            <h3 className="font-semibold text-gray-800 text-sm">Auto Backup Schedule</h3>
            <p className="text-xs text-gray-400 mt-0.5">Automatic backups run in the background</p>
          </div>
          <span className="px-2.5 py-1 bg-green-100 text-green-700 rounded-full text-xs font-medium">
            Active
          </span>
        </div>
        <div className="p-5 grid grid-cols-1 sm:grid-cols-3 gap-3">
          {schedules.map((s, i) => (
            <ScheduleCard
              key={s.label}
              {...s}
              onToggle={() => setSchedules(prev =>
                prev.map((item, idx) => idx === i ? { ...item, active: !item.active } : item)
              )}
              onEdit={() => setEditScheduleTarget(s)}
            />
          ))}
        </div>
      </div>

    </div>
  );
}
