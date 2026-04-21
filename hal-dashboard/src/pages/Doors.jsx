import { useEffect, useState, useCallback } from 'react';
import { RefreshCw, Lock, Unlock, DoorOpen, AlertTriangle, Clock } from 'lucide-react';
import { doorsApi, devicesApi } from '../services/api';
import { Btn, Card, Select, Spinner } from '../components/ui';
import { useToast } from '../hooks/useToast';

// ── State helpers ─────────────────────────────────────────────────────────────

function parseState(status) {
  const s = String(status || '').toLowerCase();
  if (s.includes('open'))   return 'open';
  if (s.includes('lock') && !s.includes('unlock')) return 'locked';
  return 'closed';
}

const STATE_CFG = {
  open:   {
    border:  'border-l-4 border-green-400',
    tint:    'bg-green-50/40',
    badge:   'bg-green-100 text-green-700 border border-green-200',
    dot:     'bg-green-500',
    icon:    'bg-green-100 text-green-600',
    label:   'Open',
  },
  locked: {
    border:  'border-l-4 border-red-400',
    tint:    'bg-red-50/30',
    badge:   'bg-red-100 text-red-700 border border-red-200',
    dot:     'bg-red-500',
    icon:    'bg-red-100 text-red-600',
    label:   'Locked',
  },
  closed: {
    border:  'border-l-4 border-gray-200',
    tint:    '',
    badge:   'bg-gray-100 text-gray-600 border border-gray-200',
    dot:     'bg-gray-400',
    icon:    'bg-gray-100 text-gray-500',
    label:   'Closed',
  },
};

// ── Door Icon with open-swing animation ──────────────────────────────────────
function DoorIcon({ state, prevState }) {
  const cfg = STATE_CFG[state];
  const swinging = prevState !== state && state === 'open';

  return (
    <div className={`w-10 h-10 rounded-xl flex items-center justify-center flex-shrink-0 transition-colors duration-300 ${cfg.icon}`}>
      <svg
        width="20" height="20" viewBox="0 0 24 24" fill="none"
        stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"
        style={{
          transformOrigin: '6px 12px',
          transform: state === 'open' ? 'perspective(40px) rotateY(-50deg)' : 'perspective(40px) rotateY(0deg)',
          transition: 'transform 0.45s cubic-bezier(0.34,1.56,0.64,1)',
          animation: swinging ? 'doorSwing 0.45s cubic-bezier(0.34,1.56,0.64,1) forwards' : undefined,
        }}>
        <path d="M13 4H6a2 2 0 0 0-2 2v12a2 2 0 0 0 2 2h7" />
        <polyline points="17 8 21 12 17 16" />
        <line x1="21" y1="12" x2="9" y2="12" />
      </svg>
    </div>
  );
}

// ── Contextual action button ──────────────────────────────────────────────────
function ActionBtn({ state, loading, onOpen, onLock, onUnlock }) {
  if (state === 'open') return (
    <button disabled={loading} onClick={onLock}
      className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold bg-red-600 text-white hover:bg-red-700 disabled:opacity-50 transition-colors">
      <Lock size={12} /> Lock
    </button>
  );
  if (state === 'locked') return (
    <button disabled={loading} onClick={onUnlock}
      className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold bg-amber-500 text-white hover:bg-amber-600 disabled:opacity-50 transition-colors">
      <Unlock size={12} /> Unlock
    </button>
  );
  // closed
  return (
    <button disabled={loading} onClick={onOpen}
      className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold bg-blue-600 text-white hover:bg-blue-700 disabled:opacity-50 transition-colors">
      <DoorOpen size={12} /> Open
    </button>
  );
}

// ── Door card ─────────────────────────────────────────────────────────────────
function DoorCard({ door, index, onAct }) {
  const rawId  = door.doorId || door.id || door.Id || door.doorID || door.DoorId || door.doorNo || door.DoorNo || (index + 1);
  const id     = Number(rawId);
  const name   = door.name || door.doorName || `Door ${index + 1}`;
  const status = door.status || door.lockStatus || door.state || door.State || 'Closed';
  const state  = parseState(status);

  const lastUser = door.lastUser || door.LastUser || null;
  const lastTime = door.lastTime || door.LastTime || door.lastActivity || null;

  const [busy, setBusy]         = useState(false);
  const [prevState, setPrevState] = useState(state);

  useEffect(() => {
    if (state !== prevState) {
      setPrevState(state);
    }
  }, [state]);

  async function doAct(fn, msg) {
    setBusy(true);
    await onAct(fn, id, name, msg);
    setBusy(false);
  }

  const cfg = STATE_CFG[state];

  return (
    <div className={`bg-white rounded-xl border border-gray-200 overflow-hidden transition-all duration-300 ${cfg.border} ${cfg.tint} hover:shadow-md`}>
      <div className="p-4">
        {/* Top row: icon + name + badge */}
        <div className="flex items-start justify-between gap-3">
          <div className="flex items-center gap-3">
            <DoorIcon state={state} prevState={prevState} />
            <div className="min-w-0">
              <p className="font-semibold text-gray-900 text-sm leading-tight">{name}</p>
              <p className="text-xs text-gray-400 font-mono mt-0.5">ID: {id}</p>
            </div>
          </div>
          <span className={`inline-flex items-center gap-1.5 px-2 py-0.5 rounded-full text-xs font-semibold flex-shrink-0 ${cfg.badge}`}>
            <span className={`w-1.5 h-1.5 rounded-full ${cfg.dot}`} />
            {cfg.label}
          </span>
        </div>

        {/* Last activity */}
        <div className="mt-3 flex items-center gap-1.5 text-xs text-gray-400 min-h-[18px]">
          <Clock size={11} className="flex-shrink-0" />
          {lastUser || lastTime ? (
            <span>
              {lastUser ? <span>Last opened by <span className="text-gray-600 font-medium">{lastUser}</span></span> : null}
              {lastUser && lastTime ? ' · ' : null}
              {lastTime ? <span>{lastTime}</span> : null}
            </span>
          ) : (
            <span className="italic">No recent activity</span>
          )}
        </div>

        {/* Divider */}
        <div className="mt-3 pt-3 border-t border-gray-100 flex items-center justify-between">
          <ActionBtn
            state={state}
            loading={busy}
            onOpen={() => doAct(doorsApi.open, `${name} opened`)}
            onLock={() => doAct(doorsApi.lock, `${name} locked`)}
            onUnlock={() => doAct(doorsApi.unlock, `${name} unlocked`)}
          />
          {/* Secondary opposite action in ghost style */}
          {state !== 'open' && (
            <button disabled={busy} onClick={() => doAct(doorsApi.open, `${name} opened`)}
              className="text-xs text-gray-400 hover:text-blue-600 transition-colors disabled:opacity-40 hidden">
              Open
            </button>
          )}
          {busy && (
            <span className="text-xs text-gray-400 animate-pulse">Sending…</span>
          )}
        </div>
      </div>
    </div>
  );
}

// ── Open All confirmation modal ───────────────────────────────────────────────
function OpenAllModal({ count, onConfirm, onClose }) {
  const [countdown, setCountdown] = useState(3);

  useEffect(() => {
    if (countdown <= 0) return;
    const id = setTimeout(() => setCountdown(c => c - 1), 1000);
    return () => clearTimeout(id);
  }, [countdown]);

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 backdrop-blur-sm p-4">
      <div className="bg-white rounded-2xl shadow-2xl w-full max-w-sm">
        <div className="px-6 py-5">
          <div className="flex items-center gap-3 mb-4">
            <div className="w-10 h-10 rounded-full bg-amber-100 flex items-center justify-center flex-shrink-0">
              <AlertTriangle size={18} className="text-amber-600" />
            </div>
            <div>
              <h3 className="font-semibold text-gray-900">Open all doors?</h3>
              <p className="text-sm text-gray-500">This will open all {count} door{count !== 1 ? 's' : ''} simultaneously.</p>
            </div>
          </div>
          <p className="text-xs text-gray-400">Make sure the area is clear before proceeding. This action will be logged.</p>
        </div>
        <div className="px-6 pb-5 flex gap-2 justify-end">
          <button onClick={onClose}
            className="px-4 py-2 text-sm font-medium text-gray-600 bg-white border border-gray-300 rounded-lg hover:bg-gray-50 transition-colors">
            Cancel
          </button>
          <button onClick={onConfirm} disabled={countdown > 0}
            className="flex items-center gap-1.5 px-4 py-2 text-sm font-medium text-white bg-blue-600 rounded-lg hover:bg-blue-700 disabled:opacity-50 disabled:cursor-not-allowed transition-colors min-w-[100px] justify-center">
            {countdown > 0 ? (
              <span className="font-mono">{countdown}s…</span>
            ) : (
              <><DoorOpen size={14} /> Open All</>
            )}
          </button>
        </div>
      </div>
    </div>
  );
}

// ── Main page ─────────────────────────────────────────────────────────────────
export default function Doors() {
  const [devices, setDevices]       = useState([]);
  const [selected, setSelected]     = useState('');
  const [doors, setDoors]           = useState([]);
  const [loading, setLoading]       = useState(true);
  const toastApi = useToast();
  const [showOpenAll, setShowOpenAll] = useState(false);
  const [lastUpdated, setLastUpdated] = useState(null);

  const notify = (m, t = 'success') => {
    if (t === 'error') toastApi.error(m);
    else if (t === 'warning') toastApi.warning(m);
    else toastApi.success(m);
  };

  const load = useCallback(async () => {
    if (!selected) { setDoors([]); setLoading(false); return; }
    setLoading(true);
    try {
      const r = await doorsApi.getAll(selected);
      if (r?.success) { setDoors(r.data || []); setLastUpdated(Date.now()); }
    } catch (e) { console.error(e); }
    finally { setLoading(false); }
  }, [selected]);

  useEffect(() => {
    devicesApi.getAll().then(r => {
      if (r?.success) {
        setDevices(r.data || []);
        if (!selected && r.data?.length) setSelected(r.data[0].deviceId || r.data[0].DeviceId);
      }
    });
  }, [selected]);

  useEffect(() => { load(); }, [load]);

  async function act(fn, doorId, _doorName, msg) {
    try {
      const r = await fn(selected, doorId);
      if (r?.success !== false) { notify(msg); load(); }
      else {
        notify(String(r?.message || 'Door action failed'), 'error');
      }
    } catch { notify('Error', 'error'); }
  }

  async function doOpenAll() {
    setShowOpenAll(false);
    try {
      const r = await doorsApi.openAll(selected);
      if (r?.success !== false) { notify('All doors opened'); load(); }
      else notify(r?.message || 'Failed', 'error');
    } catch { notify('Error', 'error'); }
  }

  async function doLockAll() {
    try {
      const r = await doorsApi.lockAll(selected);
      if (r?.success !== false) { notify('All doors locked'); load(); }
      else notify(r?.message || 'Failed', 'error');
    } catch { notify('Error', 'error'); }
  }

  // ── Summary counts ─────────────────────────────────────────────────────────
  const counts = doors.reduce(
    (acc, d) => {
      const s = parseState(d.status || d.lockStatus || d.state || d.State || 'Closed');
      acc[s] = (acc[s] || 0) + 1;
      return acc;
    },
    { open: 0, locked: 0, closed: 0 }
  );

  function lastUpdatedLabel() {
    if (!lastUpdated) return '—';
    const diff = Math.floor((Date.now() - lastUpdated) / 1000);
    if (diff < 5) return 'just now';
    if (diff < 60) return `${diff}s ago`;
    return `${Math.floor(diff / 60)}m ago`;
  }

  if (loading && doors.length === 0) return <div className="flex justify-center py-16"><Spinner /></div>;

  return (
    <div className="space-y-4">

      {/* Global keyframe for door swing */}
      <style>{`
        @keyframes doorSwing {
          0%   { transform: perspective(40px) rotateY(0deg); }
          100% { transform: perspective(40px) rotateY(-50deg); }
        }
      `}</style>

      {/* ── Header ──────────────────────────────────────────────────────── */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-bold text-gray-900">Doors</h1>
          <p className="text-sm text-gray-500">{doors.length} door{doors.length !== 1 ? 's' : ''}</p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Select value={selected} onChange={e => setSelected(e.target.value)} className="text-sm">
            <option value="">Select device…</option>
            {devices.map(d => {
              const id = d.deviceId || d.DeviceId;
              return <option key={id} value={id}>{id}</option>;
            })}
          </Select>
          <Btn variant="ghost" icon={RefreshCw} onClick={load} disabled={loading}>Refresh</Btn>
          <button
            onClick={() => setShowOpenAll(true)}
            disabled={!doors.length}
            className="flex items-center gap-1.5 px-3 py-1.5 text-sm font-medium text-blue-700 border border-blue-200 rounded-lg bg-blue-50 hover:bg-blue-100 disabled:opacity-40 disabled:cursor-not-allowed transition-colors">
            <DoorOpen size={14} /> Open All
          </button>
          <button
            onClick={doLockAll}
            disabled={!doors.length}
            className="flex items-center gap-1.5 px-3 py-1.5 text-sm font-medium text-gray-600 border border-gray-200 rounded-lg bg-white hover:bg-gray-50 disabled:opacity-40 disabled:cursor-not-allowed transition-colors">
            <Lock size={14} /> Lock All
          </button>
        </div>
      </div>

      {/* ── Summary bar ─────────────────────────────────────────────────── */}
      {doors.length > 0 && (
        <div className="flex flex-wrap items-center gap-4 px-4 py-2.5 bg-white border border-gray-200 rounded-xl text-xs text-gray-500">
          <span className="font-medium text-gray-700">{doors.length} door{doors.length !== 1 ? 's' : ''}</span>
          <span className="flex items-center gap-1.5 text-green-600 font-medium">
            <span className="w-1.5 h-1.5 rounded-full bg-green-500" />{counts.open} open
          </span>
          <span className="flex items-center gap-1.5 text-red-600 font-medium">
            <span className="w-1.5 h-1.5 rounded-full bg-red-500" />{counts.locked} locked
          </span>
          <span className="flex items-center gap-1.5">
            <span className="w-1.5 h-1.5 rounded-full bg-gray-400" />{counts.closed} closed
          </span>
          <span className="ml-auto flex items-center gap-1 text-gray-400">
            <Clock size={11} /> Last updated {lastUpdatedLabel()}
          </span>
        </div>
      )}

      {/* ── Door grid ───────────────────────────────────────────────────── */}
      {doors.length === 0 && !loading ? (
        <Card>
          <div className="flex flex-col items-center justify-center py-16 text-center">
            <div className="w-14 h-14 bg-gray-100 rounded-2xl flex items-center justify-center mb-3">
              <DoorOpen size={24} className="text-gray-300" />
            </div>
            <p className="text-gray-600 font-semibold">No doors found</p>
            <p className="text-sm text-gray-400 mt-1">Select a device with door control enabled</p>
          </div>
        </Card>
      ) : (
        <div className="grid grid-cols-1 sm:grid-cols-2 xl:grid-cols-4 gap-4">
          {doors.map((d, i) => (
            <DoorCard key={d.doorId || d.id || d.Id || i} door={d} index={i} onAct={act} />
          ))}
        </div>
      )}

      {/* ── Open All modal ───────────────────────────────────────────────── */}
      {showOpenAll && (
        <OpenAllModal
          count={doors.length}
          onConfirm={doOpenAll}
          onClose={() => setShowOpenAll(false)}
        />
      )}

    </div>
  );
}
