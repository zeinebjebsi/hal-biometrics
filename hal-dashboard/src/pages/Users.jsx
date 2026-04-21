import { useEffect, useState, useCallback, useMemo, useRef } from 'react';
import { useParams } from 'react-router-dom';
import { Users as UsersIcon, Plus, Search, Trash2, RefreshCw, User, MoreHorizontal, CreditCard, X, Check, AlertTriangle } from 'lucide-react';
import { usersApi, devicesApi, cacheApi, stableDeviceRequest } from '../services/api';
import { useDeviceCache } from '../context/DeviceContext';
import { Btn, Card, Modal, Input, Select, Spinner } from '../components/ui';
import { useToast } from '../hooks/useToast';

const EMPTY_USER = { Id: '', Name: '', CardNumber: '', Privilege: 0 };
const sleep = (ms) => new Promise(resolve => setTimeout(resolve, ms));
const STORAGE_KEY = 'users:selectedDevice';

// ── Helpers ───────────────────────────────────────────────────────────────────

function toTitleCase(str) {
  if (!str) return '';
  return String(str).toLowerCase().replace(/\b\w/g, c => c.toUpperCase());
}

function maskCard(card) {
  const s = String(card || '').replace(/\s/g, '');
  if (!s || s === '0' || s === '00000000') return null;
  if (s.length <= 4) return s;
  return '**** ' + s.slice(-4);
}

const AVATAR_COLORS = [
  ['#dbeafe', '#1d4ed8'], ['#dcfce7', '#15803d'], ['#fef3c7', '#b45309'],
  ['#fce7f3', '#be185d'], ['#ede9fe', '#6d28d9'], ['#ffedd5', '#c2410c'],
  ['#cffafe', '#0e7490'], ['#f0fdf4', '#166534'],
];

function Avatar({ name, userId }) {
  const idx = Math.abs(String(userId).split('').reduce((a, c) => a + c.charCodeAt(0), 0)) % AVATAR_COLORS.length;
  const [bg, fg] = AVATAR_COLORS[idx];
  const initials = name
    ? toTitleCase(name).trim().split(/\s+/).map(w => w[0]).slice(0, 2).join('').toUpperCase()
    : String(userId).slice(0, 2).toUpperCase();
  return (
    <span style={{ background: bg, color: fg }}
      className="inline-flex items-center justify-center w-9 h-9 rounded-full text-xs font-bold flex-shrink-0 select-none">
      {initials}
    </span>
  );
}

// ── Privilege badge ───────────────────────────────────────────────────────────
const PRIV_MAP = {
  0: { label: 'User',     bg: 'bg-gray-100',   text: 'text-gray-600',   dot: 'bg-gray-400' },
  1: { label: 'Admin',    bg: 'bg-blue-100',   text: 'text-blue-700',   dot: 'bg-blue-500' },
  2: { label: 'Operator', bg: 'bg-amber-100',  text: 'text-amber-700',  dot: 'bg-amber-500' },
  3: { label: 'Manager',  bg: 'bg-purple-100', text: 'text-purple-700', dot: 'bg-purple-500' },
  14: { label: 'Admin',   bg: 'bg-blue-100',   text: 'text-blue-700',   dot: 'bg-blue-500' },
};
function privConf(p) { return PRIV_MAP[p] || PRIV_MAP[0]; }

function PrivBadge({ privilege }) {
  const c = privConf(privilege);
  return (
    <span className={`inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full text-xs font-semibold ${c.bg} ${c.text}`}>
      <span className={`w-1.5 h-1.5 rounded-full ${c.dot}`} />
      {c.label}
    </span>
  );
}

// ── ⋯ action menu ─────────────────────────────────────────────────────────────
function ActionMenu({ onEdit, onDelete }) {
  const [open, setOpen] = useState(false);
  const ref = useRef(null);
  useEffect(() => {
    if (!open) return;
    const h = (e) => { if (ref.current && !ref.current.contains(e.target)) setOpen(false); };
    document.addEventListener('mousedown', h);
    return () => document.removeEventListener('mousedown', h);
  }, [open]);
  return (
    <div className="relative" ref={ref}>
      <button onClick={() => setOpen(o => !o)}
        className="p-1.5 rounded-lg text-gray-400 hover:text-gray-700 hover:bg-gray-100 transition-colors">
        <MoreHorizontal size={16} />
      </button>
      {open && (
        <div className="absolute right-0 z-50 mt-1 w-36 bg-white border border-gray-200 rounded-xl shadow-lg py-1 text-sm">
          <button onClick={() => { setOpen(false); onEdit(); }}
            className="w-full flex items-center gap-2 px-3 py-2 text-gray-700 hover:bg-gray-50 transition-colors">
            <User size={13} className="text-gray-400" /> Edit
          </button>
          <div className="my-1 border-t border-gray-100" />
          <button onClick={() => { setOpen(false); onDelete(); }}
            className="w-full flex items-center gap-2 px-3 py-2 text-red-600 hover:bg-red-50 transition-colors">
            <Trash2 size={13} /> Delete
          </button>
        </div>
      )}
    </div>
  );
}

// ── Delete All confirmation modal ─────────────────────────────────────────────
function DeleteAllModal({ onConfirm, onClose }) {
  const [value, setValue] = useState('');
  const valid = value === 'DELETE';
  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 backdrop-blur-sm p-4">
      <div className="bg-white rounded-2xl shadow-2xl w-full max-w-sm">
        <div className="px-6 py-5">
          <div className="flex items-center gap-3 mb-4">
            <div className="w-10 h-10 rounded-full bg-red-100 flex items-center justify-center flex-shrink-0">
              <AlertTriangle size={18} className="text-red-600" />
            </div>
            <div>
              <h3 className="font-semibold text-gray-900">Delete all users?</h3>
              <p className="text-sm text-gray-500">This action cannot be undone.</p>
            </div>
          </div>
          <p className="text-sm text-gray-600 mb-3">
            Type <span className="font-mono font-bold text-gray-900">DELETE</span> to confirm.
          </p>
          <input
            type="text"
            value={value}
            onChange={e => setValue(e.target.value)}
            placeholder="DELETE"
            className="w-full px-3 py-2 border border-gray-300 rounded-lg text-sm focus:outline-none focus:ring-2 focus:ring-red-400 font-mono"
            autoFocus
          />
        </div>
        <div className="px-6 pb-5 flex gap-2 justify-end">
          <button onClick={onClose}
            className="px-4 py-2 text-sm font-medium text-gray-600 bg-white border border-gray-300 rounded-lg hover:bg-gray-50 transition-colors">
            Cancel
          </button>
          <button onClick={onConfirm} disabled={!valid}
            className="px-4 py-2 text-sm font-medium text-white bg-red-600 rounded-lg hover:bg-red-700 disabled:opacity-40 disabled:cursor-not-allowed transition-colors">
            Delete All
          </button>
        </div>
      </div>
    </div>
  );
}

// ── Delete single confirmation modal ──────────────────────────────────────────
function DeleteUserModal({ userName, onConfirm, onClose }) {
  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/40 backdrop-blur-sm p-4">
      <div className="bg-white rounded-2xl shadow-2xl w-full max-w-sm">
        <div className="px-6 py-5">
          <div className="flex items-center gap-3 mb-3">
            <div className="w-10 h-10 rounded-full bg-red-100 flex items-center justify-center flex-shrink-0">
              <Trash2 size={18} className="text-red-600" />
            </div>
            <div>
              <h3 className="font-semibold text-gray-900">Delete user?</h3>
              <p className="text-sm text-gray-500">
                Are you sure you want to delete <span className="font-semibold text-gray-800">{userName}</span>?
              </p>
            </div>
          </div>
          <p className="text-xs text-gray-400">This will remove the user from the device. This action cannot be undone.</p>
        </div>
        <div className="px-6 pb-5 flex gap-2 justify-end">
          <button onClick={onClose}
            className="px-4 py-2 text-sm font-medium text-gray-600 bg-white border border-gray-300 rounded-lg hover:bg-gray-50 transition-colors">
            Cancel
          </button>
          <button onClick={onConfirm}
            className="px-4 py-2 text-sm font-medium text-white bg-red-600 rounded-lg hover:bg-red-700 transition-colors">
            Delete
          </button>
        </div>
      </div>
    </div>
  );
}

// ── Main page ─────────────────────────────────────────────────────────────────
export default function Users() {
  const { deviceId: paramId } = useParams();
  const { getCached, setCached, queueRequest } = useDeviceCache();
  const [devices, setDevices]   = useState([]);
  const [selected, setSelected] = useState(() => paramId || sessionStorage.getItem(STORAGE_KEY) || '');
  const [users, setUsers]       = useState(() => { const id = paramId || ''; return id ? (getCached(id, 'users') || []) : []; });
  const [count, setCount]       = useState(0);
  const [loading, setLoading]   = useState(false);
  const [loadError, setLoadError] = useState(null);
  const [search, setSearch]     = useState('');
  const [showModal, setShowModal]       = useState(false);
  const [form, setForm]                 = useState(EMPTY_USER);
  const [editing, setEditing]           = useState(false);
  const toastApi = useToast();
  const [checkedIds, setCheckedIds]     = useState(new Set());
  const [deleteTarget, setDeleteTarget] = useState(null);   // { uid, name }
  const [showDeleteAll, setShowDeleteAll] = useState(false);

  const mountedRef  = useRef(true);
  const loadingRef  = useRef(false);

  const notify = (m, t = 'success') => {
    if (t === 'error') toastApi.error(m);
    else if (t === 'warning') toastApi.warning(m);
    else toastApi.success(m);
  };

  // ── Devices ───────────────────────────────────────────────────────────────
  useEffect(() => {
    devicesApi.getAll().then(r => {
      if (mountedRef.current) {
        const list = Array.isArray(r?.data) ? r.data : [];
        setDevices(list);
        if (!selected && list.length > 0)
          setSelected(paramId || sessionStorage.getItem(STORAGE_KEY) || list[0].deviceId || list[0].DeviceId);
      }
    }).catch(() => {});
  }, [paramId, selected]);

  useEffect(() => { if (selected) sessionStorage.setItem(STORAGE_KEY, selected); }, [selected]);

  // ── Load users ────────────────────────────────────────────────────────────
  const loadUsers = useCallback(async (deviceId, forceRefresh = false) => {
    if (!deviceId || loadingRef.current) return;
    if (!forceRefresh) {
      const cached = getCached(deviceId, 'users');
      if (Array.isArray(cached)) { setUsers(cached); setCount(cached.length); setLoadError(null); return; }
    }
    loadingRef.current = true;
    setLoading(true);
    try {
      const response = await queueRequest(deviceId, () => usersApi.getAll(deviceId));
      if (!mountedRef.current) return;
      if (response?.success === false) {
        const mem = getCached(deviceId, 'users');
        if (Array.isArray(mem)) { setUsers(mem); setCount(mem.length); setLoadError(response?.message || 'Using cached users'); return; }
        const be = await cacheApi.getUsers(deviceId);
        if (Array.isArray(be?.data)) { setUsers(be.data); setCount(be.data.length); setCached(deviceId, 'users', be.data); setLoadError(response?.message || 'Using cached users'); return; }
        setLoadError(response?.message || 'Failed to load users'); return;
      }
      const d = response?.data;
      const newData = Array.isArray(d) ? d : Array.isArray(d?.users) ? d.users : Array.isArray(d?.Users) ? d.Users : (response?.success && d !== undefined ? d : Array.isArray(response) ? response : null);
      if (Array.isArray(newData)) { setUsers(newData); setCached(deviceId, 'users', newData); setCount(newData.length); setLoadError(null); }
    } catch (e) {
      const mem = getCached(deviceId, 'users');
      if (Array.isArray(mem)) { setUsers(mem); setCount(mem.length); setLoadError('Using cached users'); }
      else {
        try {
          const be = await cacheApi.getUsers(deviceId);
          if (Array.isArray(be?.data)) { setUsers(be.data); setCount(be.data.length); setCached(deviceId, 'users', be.data); setLoadError('Using cached users'); }
          else setLoadError(e?.message || 'Failed to load users');
        } catch { setLoadError(e?.message || 'Failed to load users'); }
      }
    } finally {
      if (mountedRef.current) setLoading(false);
      loadingRef.current = false;
    }
  }, [getCached, setCached, queueRequest]);

  useEffect(() => {
    if (!selected) { setUsers([]); setCount(0); return; }
    const cached = getCached(selected, 'users');
    if (Array.isArray(cached)) { setUsers(cached); setCount(cached.length); }
    mountedRef.current = true; loadingRef.current = false;
    loadUsers(selected, false);
    return () => { mountedRef.current = false; loadingRef.current = false; };
  }, [selected, loadUsers, getCached]);

  const refresh = async (force = true) => {
    if (!selected) return;
    for (let i = 0; i < 10 && loadingRef.current; i++) await sleep(200);
    await loadUsers(selected, force);
  };

  // ── Filtered list ─────────────────────────────────────────────────────────
  const filtered = useMemo(() => {
    if (!search.trim()) return users;
    const q = search.toLowerCase();
    return users.filter(u => {
      const id   = String(u.id || u.Id || u.userId || u.UserId || '');
      const name = String(u.name || u.Name || '');
      return id.toLowerCase().includes(q) || name.toLowerCase().includes(q);
    });
  }, [users, search]);

  // ── Summary stats ─────────────────────────────────────────────────────────
  const stats = useMemo(() => {
    const privCounts = {};
    let cardsAssigned = 0;
    users.forEach(u => {
      const p = u.Privilege ?? u.privilege ?? 0;
      privCounts[p] = (privCounts[p] || 0) + 1;
      const card = u.CardNumber || u.cardNumber || u.CardNo || u.cardNo || u.card || u.Card;
      if (card && card !== '0' && card !== '00000000') cardsAssigned++;
    });
    return { privCounts, cardsAssigned };
  }, [users]);

  // ── Checkbox helpers ──────────────────────────────────────────────────────
  const toggleRow = (id) => setCheckedIds(prev => { const n = new Set(prev); n.has(id) ? n.delete(id) : n.add(id); return n; });
  const allChecked  = filtered.length > 0 && checkedIds.size === filtered.length;
  const someChecked = checkedIds.size > 0 && !allChecked;
  const toggleAll   = () => allChecked ? setCheckedIds(new Set()) : setCheckedIds(new Set(filtered.map(u => String(u.Id || u.id || u.userId || u.UserId))));

  // ── Save user ─────────────────────────────────────────────────────────────
  async function save(e) {
    e.preventDefault();
    try {
      const r = editing
        ? await usersApi.update(selected, form.Id, form)
        : await usersApi.add(selected, form);
      if (r?.success === true) {
        notify(editing ? 'User updated' : 'User added');
        setShowModal(false); setForm(EMPTY_USER); setEditing(false);
        await refresh(true);
      } else {
        const msg = r?.message || r?.Message || r?.error || r?.ErrorMessage || JSON.stringify(r);
        notify('Failed: ' + (msg || 'Unknown error'), 'error');
      }
    } catch (err) { notify('Error: ' + (err.message || 'Network error'), 'error'); }
  }

  // ── Delete single ─────────────────────────────────────────────────────────
  async function confirmDelete() {
    if (!deleteTarget) return;
    const { uid } = deleteTarget;
    setDeleteTarget(null);
    try {
      const r = await stableDeviceRequest(selected, () => queueRequest(selected, () => usersApi.remove(selected, uid)), { busyRetries: 6 });
      if (r?.success) {
        notify('User deleted');
        setUsers(prev => { const updated = prev.filter(u => String(u.Id || u.id || u.userId || u.UserId) !== String(uid)); setCached(selected, 'users', updated); setCount(updated.length); return updated; });
        await refresh(true);
      } else notify('Failed: ' + (r?.message || r?.error || JSON.stringify(r)), 'error');
    } catch (err) { notify('Error: ' + (err.message || 'Network error'), 'error'); }
  }

  // ── Delete All ────────────────────────────────────────────────────────────
  async function confirmDeleteAll() {
    setShowDeleteAll(false);
    try {
      const r = await usersApi.removeAll(selected);
      if (r?.success) { notify('All users deleted'); setUsers([]); setCount(0); setCached(selected, 'users', []); }
      else notify(r?.message || 'Failed', 'error');
    } catch { notify('Error', 'error'); }
  }

  // ── Bulk delete ───────────────────────────────────────────────────────────
  async function bulkDelete() {
    if (!checkedIds.size) return;
    let failed = 0;
    for (const uid of checkedIds) {
      try {
        const r = await stableDeviceRequest(selected, () => queueRequest(selected, () => usersApi.remove(selected, uid)), { busyRetries: 3 });
        if (!r?.success) failed++;
        else setUsers(prev => { const up = prev.filter(u => String(u.Id || u.id || u.userId || u.UserId) !== String(uid)); setCached(selected, 'users', up); setCount(up.length); return up; });
      } catch { failed++; }
    }
    setCheckedIds(new Set());
    if (failed) notify(`${failed} deletion(s) failed`, 'error');
    else notify(`${checkedIds.size} user(s) deleted`);
    await refresh(true);
  }

  const selectedDevice   = devices.find(d => (d.deviceId || d.DeviceId) === selected);
  const isDeviceConnected = selectedDevice?.status === 'Connected' || selectedDevice?.Status === 'Connected';

  return (
    <div className="space-y-4">

      {/* ── Header ────────────────────────────────────────────────────────── */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-bold text-gray-900">Users</h1>
          <p className="text-sm text-gray-500">
            {count} registered user{count !== 1 ? 's' : ''}
            {selected && !isDeviceConnected ? ' · Device disconnected' : ''}
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          <Select value={selected} onChange={e => { setSelected(e.target.value); setCheckedIds(new Set()); }} className="text-sm">
            <option value="">Select device…</option>
            {devices.map(d => {
              const id = d.deviceId || d.DeviceId;
              const conn = d.status === 'Connected' || d.Status === 'Connected';
              return <option key={id} value={id}>{id} {conn ? '✓' : '✗'}</option>;
            })}
          </Select>
          <div className="relative">
            <Search size={13} className="absolute left-2.5 top-1/2 -translate-y-1/2 text-gray-400 pointer-events-none" />
            <input
              type="text"
              placeholder="Search users…"
              value={search}
              onChange={e => setSearch(e.target.value)}
              className="pl-8 pr-7 py-1.5 text-sm border border-gray-300 rounded-lg focus:outline-none focus:ring-2 focus:ring-blue-400 w-44"
            />
            {search && (
              <button onClick={() => setSearch('')} className="absolute right-2 top-1/2 -translate-y-1/2 text-gray-400 hover:text-gray-600">
                <X size={12} />
              </button>
            )}
          </div>
          <Btn variant="ghost" icon={RefreshCw} onClick={refresh}>Refresh</Btn>
          <button
            onClick={() => setShowDeleteAll(true)}
            disabled={!users.length || !isDeviceConnected}
            className="flex items-center gap-1.5 px-3 py-1.5 text-sm font-medium text-red-600 border border-red-200 rounded-lg hover:bg-red-50 disabled:opacity-40 disabled:cursor-not-allowed transition-colors">
            <Trash2 size={14} /> Delete All
          </button>
          <Btn icon={Plus} onClick={() => { setEditing(false); setForm(EMPTY_USER); setShowModal(true); }} disabled={!isDeviceConnected}>
            Add User
          </Btn>
        </div>
      </div>

      {/* ── Summary bar ───────────────────────────────────────────────────── */}
      {users.length > 0 && (
        <div className="flex flex-wrap items-center gap-4 px-4 py-2.5 bg-white border border-gray-200 rounded-xl text-xs text-gray-500">
          <span className="flex items-center gap-1.5">
            <UsersIcon size={12} className="text-gray-400" />
            <span className="font-medium text-gray-700">{users.length}</span> user{users.length !== 1 ? 's' : ''}
          </span>
          {Object.entries(stats.privCounts).map(([p, n]) => {
            const c = privConf(Number(p));
            return (
              <span key={p} className={`flex items-center gap-1 font-medium ${c.text}`}>
                <span className={`w-1.5 h-1.5 rounded-full ${c.dot}`} />
                {n} {c.label}{n !== 1 ? 's' : ''}
              </span>
            );
          })}
          <span className="flex items-center gap-1.5">
            <CreditCard size={12} className="text-gray-400" />
            <span className="font-medium text-gray-700">{stats.cardsAssigned}</span> card{stats.cardsAssigned !== 1 ? 's' : ''} assigned
          </span>
        </div>
      )}

      {loadError && (
        <div className="px-4 py-3 bg-yellow-50 border border-yellow-200 rounded-xl text-sm text-yellow-800">
          {loadError}
        </div>
      )}

      {/* ── Table ─────────────────────────────────────────────────────────── */}
      <Card>
        {loading && users.length === 0 ? (
          <Spinner />
        ) : !selected ? (
          <div className="flex flex-col items-center justify-center py-16 text-center">
            <div className="w-14 h-14 bg-gray-100 rounded-2xl flex items-center justify-center mb-3">
              <UsersIcon size={24} className="text-gray-300" />
            </div>
            <p className="text-gray-600 font-semibold">No device selected</p>
            <p className="text-sm text-gray-400 mt-1">Choose a device from the dropdown above</p>
          </div>
        ) : filtered.length === 0 ? (
          <div className="flex flex-col items-center justify-center py-16 text-center">
            <div className="w-14 h-14 bg-gray-100 rounded-2xl flex items-center justify-center mb-3">
              {search ? <Search size={24} className="text-gray-300" /> : <UsersIcon size={24} className="text-gray-300" />}
            </div>
            {search ? (
              <>
                <p className="text-gray-600 font-semibold">No results for "{search}"</p>
                <p className="text-sm text-gray-400 mt-1">Try a different name or user ID</p>
                <button onClick={() => setSearch('')} className="mt-3 text-sm text-blue-600 hover:underline">Clear search</button>
              </>
            ) : (
              <>
                <p className="text-gray-600 font-semibold">No users found</p>
                <p className="text-sm text-gray-400 mt-1">Add a user to get started</p>
              </>
            )}
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead>
                <tr className="bg-gray-50 text-xs font-semibold text-gray-500 uppercase tracking-wide border-b border-gray-100">
                  <th className="px-4 py-3 w-10">
                    <input
                      type="checkbox"
                      checked={allChecked}
                      ref={el => { if (el) el.indeterminate = someChecked; }}
                      onChange={toggleAll}
                      className="w-4 h-4 rounded border-gray-300 text-blue-600 focus:ring-blue-400 cursor-pointer"
                    />
                  </th>
                  <th className="px-4 py-3 text-left">User</th>
                  <th className="px-4 py-3 text-left">User ID</th>
                  <th className="px-4 py-3 text-left">Card</th>
                  <th className="px-4 py-3 text-left">Privilege</th>
                  <th className="px-4 py-3 text-right">Actions</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-gray-50">
                {filtered.map((u, index) => {
                  const uid  = String(u.Id || u.id || u.userId || u.UserId || index);
                  const name = toTitleCase(u.Name || u.name || '');
                  const rawCard = u.CardNumber || u.cardNumber || u.CardNo || u.cardNo || u.card || u.Card;
                  const maskedCard = maskCard(rawCard);
                  const priv = u.Privilege ?? u.privilege ?? 0;
                  const isChecked = checkedIds.has(uid);

                  return (
                    <tr key={`${selected}-${uid}`}
                      onClick={() => toggleRow(uid)}
                      className={`transition-colors cursor-pointer ${isChecked ? 'bg-blue-50/60' : 'hover:bg-gray-50'}`}>
                      <td className="px-4 py-3" onClick={e => e.stopPropagation()}>
                        <input
                          type="checkbox"
                          checked={isChecked}
                          onChange={() => toggleRow(uid)}
                          className="w-4 h-4 rounded border-gray-300 text-blue-600 focus:ring-blue-400 cursor-pointer"
                        />
                      </td>
                      <td className="px-4 py-3">
                        <div className="flex items-center gap-3">
                          <Avatar name={name || uid} userId={uid} />
                          <span className="font-medium text-gray-800 text-sm">
                            {name || <span className="text-gray-400 italic">Unnamed</span>}
                          </span>
                        </div>
                      </td>
                      <td className="px-4 py-3 font-mono text-xs text-gray-500">{uid}</td>
                      <td className="px-4 py-3">
                        {maskedCard ? (
                          <span className="flex items-center gap-1.5 font-mono text-xs text-gray-700">
                            <CreditCard size={12} className="text-gray-400" />
                            {maskedCard}
                          </span>
                        ) : (
                          <span className="flex items-center gap-1.5 text-xs text-gray-400">
                            Not assigned
                            <button
                              onClick={e => { e.stopPropagation(); setEditing(true); setForm({ Id: uid, Name: u.Name || u.name || '', CardNumber: '', Privilege: priv }); setShowModal(true); }}
                              className="text-blue-500 hover:text-blue-700 hover:underline font-medium">
                              + Assign
                            </button>
                          </span>
                        )}
                      </td>
                      <td className="px-4 py-3">
                        <PrivBadge privilege={priv} />
                      </td>
                      <td className="px-4 py-3 text-right" onClick={e => e.stopPropagation()}>
                        <ActionMenu
                          onEdit={() => { setEditing(true); setForm({ Id: uid, Name: u.Name || u.name || '', CardNumber: rawCard || '', Privilege: priv }); setShowModal(true); }}
                          onDelete={() => setDeleteTarget({ uid, name: name || `User ${uid}` })}
                        />
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </Card>

      {/* ── Bulk action bar ───────────────────────────────────────────────── */}
      {checkedIds.size > 0 && (
        <div className="fixed bottom-6 left-1/2 -translate-x-1/2 z-40 flex items-center gap-4 px-5 py-3 bg-gray-900 text-white rounded-2xl shadow-2xl">
          <span className="flex items-center gap-2 text-sm font-medium">
            <Check size={14} className="text-blue-400" />
            {checkedIds.size} selected
          </span>
          <div className="w-px h-4 bg-gray-700" />
          <button onClick={() => setCheckedIds(new Set())} className="text-sm text-gray-400 hover:text-white transition-colors">
            Deselect
          </button>
          <button onClick={bulkDelete}
            className="flex items-center gap-1.5 px-3 py-1.5 bg-red-600 hover:bg-red-700 rounded-lg text-sm font-medium transition-colors">
            <Trash2 size={13} /> Delete selected
          </button>
        </div>
      )}

      {/* ── Edit / Add modal ──────────────────────────────────────────────── */}
      {showModal && (
        <Modal title={editing ? 'Edit User' : 'Add User'} onClose={() => { setShowModal(false); setForm(EMPTY_USER); setEditing(false); }}
          footer={
            <div className="flex gap-2 justify-end">
              <Btn variant="ghost" onClick={() => { setShowModal(false); setForm(EMPTY_USER); setEditing(false); }}>Cancel</Btn>
              <Btn onClick={save}>{editing ? 'Save changes' : 'Add User'}</Btn>
            </div>
          }>
          <form onSubmit={save} className="space-y-4">
            <Input label="User ID"      value={form.Id}         onChange={e => setForm({ ...form, Id: e.target.value })}         disabled={editing} />
            <Input label="Name"         value={form.Name}       onChange={e => setForm({ ...form, Name: e.target.value })} />
            <Input label="Card Number"  value={form.CardNumber} onChange={e => setForm({ ...form, CardNumber: e.target.value })} placeholder="Leave empty if not assigned" />
          </form>
        </Modal>
      )}

      {/* ── Delete single confirmation ────────────────────────────────────── */}
      {deleteTarget && (
        <DeleteUserModal
          userName={deleteTarget.name}
          onConfirm={confirmDelete}
          onClose={() => setDeleteTarget(null)}
        />
      )}

      {/* ── Delete All confirmation ───────────────────────────────────────── */}
      {showDeleteAll && (
        <DeleteAllModal
          onConfirm={confirmDeleteAll}
          onClose={() => setShowDeleteAll(false)}
        />
      )}

    </div>
  );
}
