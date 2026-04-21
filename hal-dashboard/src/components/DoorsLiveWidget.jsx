import { useEffect, useState, useCallback } from 'react';
import { DoorOpen, Lock, RefreshCw, Clock } from 'lucide-react';
import { doorsApi, devicesApi } from '../services/api';

const POLL_MS = 10_000;

function parseState(status) {
  const s = String(status || '').toLowerCase();
  if (s.includes('open'))                        return 'open';
  if (s.includes('lock') && !s.includes('unlock')) return 'locked';
  return 'closed';
}

const STATE_CFG = {
  open:   { label: 'Open',   badge: 'bg-green-100 dark:bg-green-900/40 text-green-700 dark:text-green-400 border-green-200 dark:border-green-700', dot: 'bg-green-500', icon: 'text-green-600 dark:text-green-400', border: 'border-l-4 border-green-400 dark:border-green-500' },
  locked: { label: 'Locked', badge: 'bg-red-100 dark:bg-red-900/40 text-red-700 dark:text-red-400 border-red-200 dark:border-red-700',           dot: 'bg-red-500',   icon: 'text-red-600 dark:text-red-400',   border: 'border-l-4 border-red-400 dark:border-red-500' },
  closed: { label: 'Closed', badge: 'bg-gray-100 dark:bg-gray-700 text-gray-600 dark:text-gray-300 border-gray-200 dark:border-gray-600',         dot: 'bg-gray-400',  icon: 'text-gray-400 dark:text-gray-500', border: 'border-l-4 border-gray-200 dark:border-gray-700' },
};

function MiniDoorCard({ door, index }) {
  const rawId = door.doorId || door.id || door.Id || (index + 1);
  const name  = door.name || door.doorName || `Door ${index + 1}`;
  const status = door.status || door.lockStatus || door.state || 'Closed';
  const state  = parseState(status);
  const cfg    = STATE_CFG[state];
  const lastUser = door.lastUser || door.LastUser || null;
  const lastTime = door.lastTime || door.LastTime || null;

  return (
    <div className={`bg-white dark:bg-gray-800 rounded-xl border border-gray-200 dark:border-gray-700 overflow-hidden transition-colors ${cfg.border}`}>
      <div className="p-3">
        <div className="flex items-center justify-between gap-2 mb-1.5">
          <div className="flex items-center gap-2">
            <div className={`w-7 h-7 rounded-lg bg-gray-100 dark:bg-gray-700 flex items-center justify-center ${cfg.icon}`}>
              {state === 'locked' ? <Lock size={13} /> : <DoorOpen size={13} />}
            </div>
            <div>
              <p className="text-xs font-semibold text-gray-800 dark:text-gray-100 leading-tight">{name}</p>
              <p className="text-[10px] text-gray-400 dark:text-gray-500 font-mono">ID: {rawId}</p>
            </div>
          </div>
          <span className={`inline-flex items-center gap-1 px-1.5 py-0.5 rounded-full text-[10px] font-semibold border ${cfg.badge}`}>
            <span className={`w-1 h-1 rounded-full ${cfg.dot}`} />{cfg.label}
          </span>
        </div>
        <div className="flex items-center gap-1 text-[10px] text-gray-400 dark:text-gray-500">
          <Clock size={9} className="flex-shrink-0" />
          {lastUser
            ? <span>Opened by <span className="text-gray-600 dark:text-gray-300 font-medium">{lastUser}</span>{lastTime ? ` · ${lastTime}` : ''}</span>
            : <span className="italic">No recent activity</span>
          }
        </div>
      </div>
    </div>
  );
}

export default function DoorsLiveWidget() {
  const [doors,     setDoors]     = useState([]);
  const [deviceId,  setDeviceId]  = useState('');
  const [loading,   setLoading]   = useState(true);
  const [lastPoll,  setLastPoll]  = useState(null);

  // Pick first available device
  useEffect(() => {
    devicesApi.getAll().then(r => {
      if (r?.success && Array.isArray(r.data) && r.data.length > 0) {
        setDeviceId(r.data[0].deviceId || r.data[0].DeviceId || '');
      } else {
        setLoading(false);
      }
    }).catch(() => setLoading(false));
  }, []);

  const poll = useCallback(async () => {
    if (!deviceId) return;
    try {
      const r = await doorsApi.getAll(deviceId);
      if (r?.success) { setDoors(r.data || []); setLastPoll(Date.now()); }
    } catch {}
    finally { setLoading(false); }
  }, [deviceId]);

  useEffect(() => {
    if (!deviceId) return;
    poll();
    const id = setInterval(poll, POLL_MS);
    return () => clearInterval(id);
  }, [poll, deviceId]);

  const counts = doors.reduce((acc, d) => {
    const s = parseState(d.status || d.lockStatus || d.state || 'Closed');
    acc[s] = (acc[s] || 0) + 1;
    return acc;
  }, { open: 0, locked: 0, closed: 0 });

  function lastPollLabel() {
    if (!lastPoll) return '—';
    const s = Math.floor((Date.now() - lastPoll) / 1000);
    if (s < 5) return 'just now';
    if (s < 60) return `${s}s ago`;
    return `${Math.floor(s / 60)}m ago`;
  }

  return (
    <div className="bg-white dark:bg-gray-800 rounded-2xl border border-gray-200 dark:border-gray-700 shadow-sm">
      {/* Header */}
      <div className="flex items-center justify-between px-4 py-3 border-b border-gray-100 dark:border-gray-700">
        <div className="flex items-center gap-2">
          <DoorOpen size={15} className="text-gray-400" />
          <h3 className="font-semibold text-gray-800 dark:text-gray-100 text-sm">Doors Live</h3>
        </div>
        <div className="flex items-center gap-3">
          {/* Summary chips */}
          {doors.length > 0 && (
            <div className="flex items-center gap-2 text-[11px]">
              <span className="text-green-600 dark:text-green-400 font-medium">{counts.open} open</span>
              <span className="text-gray-300 dark:text-gray-600">·</span>
              <span className="text-gray-500 dark:text-gray-400">{counts.closed} closed</span>
              <span className="text-gray-300 dark:text-gray-600">·</span>
              <span className="text-red-500 dark:text-red-400 font-medium">{counts.locked} locked</span>
            </div>
          )}
          <div className="flex items-center gap-1 text-[10px] text-gray-400 dark:text-gray-500">
            <RefreshCw size={9} />
            {lastPollLabel()}
          </div>
        </div>
      </div>

      {/* Content */}
      <div className="p-3">
        {loading ? (
          <div className="flex justify-center py-8">
            <div className="w-6 h-6 border-2 border-blue-200 border-t-blue-600 rounded-full animate-spin" />
          </div>
        ) : doors.length === 0 ? (
          <div className="flex flex-col items-center justify-center py-8 text-center">
            <DoorOpen size={24} className="text-gray-200 dark:text-gray-600 mb-2" />
            <p className="text-xs text-gray-400 dark:text-gray-500">No doors found</p>
          </div>
        ) : (
          <div className="grid grid-cols-2 gap-2">
            {doors.map((d, i) => (
              <MiniDoorCard key={d.doorId || d.id || i} door={d} index={i} />
            ))}
          </div>
        )}
      </div>
    </div>
  );
}
