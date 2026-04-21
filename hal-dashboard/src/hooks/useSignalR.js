import { useEffect, useRef, useState, useCallback, useMemo } from 'react';

// Base URL without /signalr - jQuery SignalR adds it automatically
const SIGNALR_URL = 'http://localhost:8080';
const MAX_RETRIES = 2; // Reduced retries - non-essential feature
const RETRY_DELAY = 10000; // 10 seconds between retries

// Global connection instance to prevent multiple connections
let globalConnection = null;
let globalConnectionPromise = null;
let globalSubscribers = new Set();

/**
 * Hook to connect to legacy ASP.NET SignalR hub and receive real-time device events.
 * Uses a single global connection shared across all hook instances.
 */
export function useSignalR({ deviceId, onEvent, eventTypes = [] }) {
  const [isConnected, setIsConnected] = useState(false);
  const [error, setError] = useState(null);
  const isMountedRef = useRef(true);
  const subscriberIdRef = useRef(null);

  // Create stable callback ref
  const onEventRef = useRef(onEvent);
  onEventRef.current = onEvent;
  
  // Fix 14: Stabilize eventTypes to prevent re-renders
  const stableEventTypesKey = useMemo(() => eventTypes.join(','), [eventTypes.join(',')]);
  const stableEventTypes = useMemo(() => eventTypes, [stableEventTypesKey]);

  useEffect(() => {
    isMountedRef.current = true;
    const subscriberId = Symbol('subscriber');
    subscriberIdRef.current = subscriberId;
    globalSubscribers.add(subscriberId);

    // Event handler for this subscriber
    const handleEvent = (event) => {
      if (!isMountedRef.current) return;
      
      // Filter by device if specified
      if (deviceId && event.deviceId !== deviceId) return;
      
      // Filter by event type if specified (use stable reference)
      if (stableEventTypes.length > 0 && !stableEventTypes.includes(event.eventType)) return;
      
      onEventRef.current?.(event);
    };

    // Connect to SignalR (shared connection)
    const connectToHub = async () => {
      // Check if jQuery and SignalR are available
      if (typeof window === 'undefined' || !window.$ || !window.$.hubConnection) {
        console.warn('[SignalR] jQuery SignalR not available');
        return;
      }

      // If already connected, just update state
      if (globalConnection?.connection?.state === 1) { // 1 = connected
        if (isMountedRef.current) {
          setIsConnected(true);
          setError(null);
        }
        return;
      }

      // If connection in progress, wait for it
      if (globalConnectionPromise) {
        try {
          await globalConnectionPromise;
          if (isMountedRef.current) {
            setIsConnected(true);
            setError(null);
          }
        } catch {
          if (isMountedRef.current) setError('Connection failed');
        }
        return;
      }

      // Create new connection
      globalConnectionPromise = createConnection(handleEvent, setIsConnected, setError);
      try {
        await globalConnectionPromise;
      } catch {
        // Error already handled in createConnection
      }
    };

    // Delay initial connection to let page load
    const timeout = setTimeout(() => {
      if (isMountedRef.current) {
        connectToHub();
      }
    }, 500);

    return () => {
      isMountedRef.current = false;
      clearTimeout(timeout);
      globalSubscribers.delete(subscriberId);
      
      // Only disconnect if no more subscribers
      if (globalSubscribers.size === 0) {
        cleanupConnection();
      }
    };
  }, [deviceId, stableEventTypesKey]); // Use stable key instead of eventTypes.join

  return { isConnected, error };
}

// Create shared connection
async function createConnection(eventHandler, setConnected, setError) {
  const $ = window.$;
  let retryCount = 0;

  const attemptConnection = async () => {
    try {
      // IMPORTANT: Create connection WITHOUT credentials to avoid CORS issues
      const connection = $.hubConnection(SIGNALR_URL, { 
        useDefaultPath: true,
        withCredentials: false  // Disable credentials to work with CORS
      });
      connection.logging = false;

      const proxy = connection.createHubProxy('deviceEvents');

      // Handle incoming events - broadcast to all handlers
      proxy.on('onEvent', (event) => {
        console.log('[SignalR] Event received:', event);
        eventHandler(event);
      });

      // Handle state changes
      connection.stateChanged((change) => {
        if (change.newState === $.signalR.connectionState.connected) {
          setConnected(true);
          setError(null);
          retryCount = 0;
        } else if (change.newState === $.signalR.connectionState.disconnected) {
          setConnected(false);
          
          // Auto-reconnect with limited retries
          if (retryCount < MAX_RETRIES && globalSubscribers.size > 0) {
            retryCount++;
            setTimeout(attemptConnection, RETRY_DELAY);
          }
        }
      });

      connection.error(() => {
        // Silently handle - disconnected handler will retry
      });

      await connection.start();
      
      console.log('[SignalR] Connected');
      setConnected(true);
      
      // Subscribe to all events
      await proxy.invoke('SubscribeToAll');
      
      globalConnection = { connection, proxy };
      globalConnectionPromise = null;
      
    } catch (err) {
      console.error('[SignalR] Connection failed:', err.message);
      setConnected(false);
      
      if (retryCount < MAX_RETRIES && globalSubscribers.size > 0) {
        retryCount++;
        setTimeout(attemptConnection, RETRY_DELAY);
      } else {
        setError('Real-time updates unavailable');
        globalConnectionPromise = null;
      }
    }
  };

  await attemptConnection();
}

// Cleanup connection
function cleanupConnection() {
  if (globalConnection) {
    try {
      globalConnection.connection.stop();
    } catch {
      // Ignore cleanup errors
    }
    globalConnection = null;
  }
  globalConnectionPromise = null;
}

/**
 * Hook specifically for attendance events.
 */
export function useAttendanceEvents(deviceId, onAttendance) {
  return useSignalR({
    deviceId,
    onEvent: onAttendance,
    eventTypes: ['attendance']
  });
}

/**
 * Hook for all device events.
 */
export function useDeviceEvents(deviceId, onEvent) {
  return useSignalR({
    deviceId,
    onEvent
  });
}
