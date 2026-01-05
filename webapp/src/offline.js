// Offline and PWA functionality

let db = null;

// Initialize IndexedDB for pending mutations
async function initDB() {
  return new Promise((resolve, reject) => {
    const request = indexedDB.open('batalj-offline', 1);

    request.onerror = () => reject(request.error);
    request.onsuccess = () => {
      db = request.result;
      resolve(db);
    };

    request.onupgradeneeded = (event) => {
      const db = event.target.result;
      if (!db.objectStoreNames.contains('pending-mutations')) {
        db.createObjectStore('pending-mutations', { keyPath: 'id', autoIncrement: true });
      }
    };
  });
}

// Queue a mutation for later sync when online
export async function queueMutation(url, method, headers, body) {
  if (!db) {
    await initDB();
  }

  const transaction = db.transaction(['pending-mutations'], 'readwrite');
  const store = transaction.objectStore('pending-mutations');

  const mutation = {
    url,
    method,
    headers: Object.fromEntries(headers.entries()),
    body,
    timestamp: Date.now()
  };

  return new Promise((resolve, reject) => {
    const request = store.add(mutation);
    request.onsuccess = () => {
      // Request background sync
      if ('serviceWorker' in navigator && 'sync' in registration) {
        navigator.serviceWorker.ready.then(reg => {
          return reg.sync.register('sync-mutations');
        });
      }
      resolve(request.result);
    };
    request.onerror = () => reject(request.error);
  });
}

// Get all pending mutations
export async function getPendingMutations() {
  if (!db) {
    await initDB();
  }

  const transaction = db.transaction(['pending-mutations'], 'readonly');
  const store = transaction.objectStore('pending-mutations');

  return new Promise((resolve, reject) => {
    const request = store.getAll();
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error);
  });
}

// Clear a pending mutation by ID
export async function clearMutation(id) {
  if (!db) {
    await initDB();
  }

  const transaction = db.transaction(['pending-mutations'], 'readwrite');
  const store = transaction.objectStore('pending-mutations');

  return new Promise((resolve, reject) => {
    const request = store.delete(id);
    request.onsuccess = () => resolve();
    request.onerror = () => reject(request.error);
  });
}

// Register service worker
export async function registerServiceWorker() {
  if ('serviceWorker' in navigator) {
    try {
      const registration = await navigator.serviceWorker.register('/sw.js');
      console.log('Service Worker registered:', registration);

      // Listen for updates
      registration.addEventListener('updatefound', () => {
        const newWorker = registration.installing;
        newWorker.addEventListener('statechange', () => {
          if (newWorker.state === 'installed' && navigator.serviceWorker.controller) {
            // New service worker available
            console.log('New service worker available');
            // Could show a notification to the user here
          }
        });
      });

      // Listen for messages from service worker
      navigator.serviceWorker.addEventListener('message', (event) => {
        if (event.data.type === 'MUTATION_SYNCED') {
          console.log('Mutation synced:', event.data.mutation);
          // Could trigger a UI update here
          window.dispatchEvent(new CustomEvent('mutation-synced', {
            detail: event.data.mutation
          }));
        }
      });

      return registration;
    } catch (error) {
      console.error('Service Worker registration failed:', error);
    }
  }
}

// Check if app is running in standalone mode (installed as PWA)
export function isStandalone() {
  return window.matchMedia('(display-mode: standalone)').matches ||
         window.navigator.standalone === true;
}

// Check if app is online
export function isOnline() {
  return navigator.onLine;
}

// Listen for online/offline events
export function setupOnlineListeners(onOnline, onOffline) {
  window.addEventListener('online', () => {
    console.log('App is online');
    if (onOnline) onOnline();

    // Trigger sync when coming online
    if ('serviceWorker' in navigator && 'sync' in registration) {
      navigator.serviceWorker.ready.then(reg => {
        return reg.sync.register('sync-mutations');
      });
    }
  });

  window.addEventListener('offline', () => {
    console.log('App is offline');
    if (onOffline) onOffline();
  });
}

// Initialize offline functionality
export async function initOffline() {
  await initDB();
  await registerServiceWorker();
}
