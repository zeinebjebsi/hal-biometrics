import { useEffect, useState, useCallback } from 'react';
import { devicesApi, backupApi } from '../services/api';

const POLL_MS = 30_000;

/**
 * Polls device list and backup list every 30s.
 * Returns badge counts for the sidebar:
 *   deviceBadge  — number of devices that are NOT Connected
 *   backupBadge  — 1 if last backup is >24h old or has a failed status, else 0
 */
export function useDeviceHealth() {
  const [deviceBadge, setDeviceBadge] = useState(0);
  const [backupBadge, setBackupBadge] = useState(0);

  const check = useCallback(async () => {
    try {
      const dr = await devicesApi.getAll();
      if (dr?.success && Array.isArray(dr.data)) {
        const unhealthy = dr.data.filter(d => {
          const s = String(d.status || d.Status || '').toLowerCase();
          return s !== 'connected' && s !== 'online';
        }).length;
        setDeviceBadge(unhealthy);
      }
    } catch {}

    try {
      const br = await backupApi.getAll();
      if (br?.success && Array.isArray(br.data) && br.data.length > 0) {
        const newest = br.data.reduce((a, b) => {
          const ta = new Date(a.createdAt || 0).getTime();
          const tb = new Date(b.createdAt || 0).getTime();
          return tb > ta ? b : a;
        });
        const age = Date.now() - new Date(newest.createdAt || 0).getTime();
        const olderThan24h = age > 24 * 60 * 60 * 1000;
        const failed = String(newest.status || '').toLowerCase() === 'failed';
        setBackupBadge(olderThan24h || failed ? 1 : 0);
      }
    } catch {}
  }, []);

  useEffect(() => {
    check();
    const id = setInterval(check, POLL_MS);
    return () => clearInterval(id);
  }, [check]);

  return { deviceBadge, backupBadge };
}
