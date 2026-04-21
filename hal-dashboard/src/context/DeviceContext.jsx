import { createContext, useContext, useCallback, useRef } from 'react';

const DeviceContext = createContext(null);

const CACHE_CONFIG = {
  info: 24 * 60 * 60 * 1000,
  users: 24 * 60 * 60 * 1000,
  attendance: 24 * 60 * 60 * 1000,
  audit: 5 * 60 * 1000,
  health: 2 * 60 * 1000,
  doors: 12 * 60 * 60 * 1000
};

const DEFAULT_TTL = 24 * 60 * 60 * 1000;
const SESSION_KEY = 'hal_device_cache';

function loadFromSession() {
  try {
    const raw = sessionStorage.getItem(SESSION_KEY);
    return raw ? JSON.parse(raw) : {};
  } catch { return {}; }
}

function saveToSession(cache) {
  try { sessionStorage.setItem(SESSION_KEY, JSON.stringify(cache)); }
  catch { /* quota exceeded or unavailable */ }
}

export function DeviceProvider({ children }) {
  const cache = useRef(loadFromSession());
  const queues = useRef({});

  const getCached = useCallback((deviceId, key) => {
    const cacheKey = `${deviceId}:${key}`;
    const entry = cache.current[cacheKey];
    if (!entry) return null;
    const ttl = CACHE_CONFIG[key] ?? DEFAULT_TTL;
    if (Date.now() - entry.ts > ttl) {
      delete cache.current[cacheKey];
      saveToSession(cache.current);
      return null;
    }
    return entry.data;
  }, []);

  const setCached = useCallback((deviceId, key, data) => {
    cache.current[`${deviceId}:${key}`] = { data, ts: Date.now() };
    saveToSession(cache.current);
  }, []);

  const getCacheTime = useCallback((deviceId, key) => {
    const cacheKey = `${deviceId}:${key}`;
    const entry = cache.current[cacheKey];
    if (!entry) return null;
    const ttl = CACHE_CONFIG[key] ?? DEFAULT_TTL;
    if (Date.now() - entry.ts > ttl) {
      delete cache.current[cacheKey];
      saveToSession(cache.current);
      return null;
    }
    return entry.ts;
  }, []);

  const isCacheFresh = useCallback((deviceId) => {
    return ['info', 'users', 'attendance'].every(k => {
      const entry = cache.current[`${deviceId}:${k}`];
      if (!entry) return false;
      const ttl = CACHE_CONFIG[k] ?? DEFAULT_TTL;
      return (Date.now() - entry.ts) < ttl;
    });
  }, []);

  const invalidate = useCallback((deviceId) => {
    if (!deviceId) {
      cache.current = {};
    } else {
      Object.keys(cache.current)
        .filter(k => k.startsWith(`${deviceId}:`))
        .forEach(k => delete cache.current[k]);
    }
    saveToSession(cache.current);
  }, []);

  const queueRequest = useCallback((deviceId, fn) => {
    if (!queues.current[deviceId]) {
      queues.current[deviceId] = Promise.resolve();
    }
    const next = queues.current[deviceId]
      .then(() => fn())
      .catch(() => fn());
    queues.current[deviceId] = next.then(() => {}, () => {});
    return next;
  }, []);

  return (
    <DeviceContext.Provider value={{
      getCached,
      setCached,
      getCacheTime,
      isCacheFresh,
      invalidate,
      queueRequest
    }}>
      {children}
    </DeviceContext.Provider>
  );
}

export const useDeviceCache = () => useContext(DeviceContext);
