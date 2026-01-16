const CACHE_NAME = 'batalj-v1';
const RUNTIME_CACHE = 'batalj-runtime';
const API_CACHE = 'batalj-api';

// Assets to cache on install
// Note: Only cache index.html on install. Other assets (JS, CSS) will be cached
// dynamically by the runtime cache as they are requested.
const PRECACHE_ASSETS = [
  '/',
  '/index.html',
  '/manifest.json',
  '/trophy.svg'
];

// Install event - precache assets
self.addEventListener('install', (event) => {
  console.log('[ServiceWorker] Install');
  event.waitUntil(
    caches.open(CACHE_NAME).then((cache) => {
      console.log('[ServiceWorker] Precaching app shell');
      return cache.addAll(PRECACHE_ASSETS);
    }).then(() => {
      return self.skipWaiting();
    })
  );
});

// Activate event - cleanup old caches
self.addEventListener('activate', (event) => {
  console.log('[ServiceWorker] Activate');
  const currentCaches = [CACHE_NAME, RUNTIME_CACHE, API_CACHE];
  event.waitUntil(
    caches.keys().then((cacheNames) => {
      return cacheNames.filter((cacheName) => !currentCaches.includes(cacheName));
    }).then((cachesToDelete) => {
      return Promise.all(cachesToDelete.map((cacheToDelete) => {
        return caches.delete(cacheToDelete);
      }));
    }).then(() => self.clients.claim())
  );
});

// Listen for messages from the app (e.g., WebSocket updates)
self.addEventListener('message', (event) => {
  if (event.data && event.data.type === 'INVALIDATE_API_CACHE') {
    console.log('[ServiceWorker] Invalidating API cache due to WebSocket update');
    caches.open(API_CACHE).then((cache) => {
      cache.keys().then((keys) => {
        keys.forEach((key) => {
          const keyUrl = new URL(key.url);
          if (keyUrl.pathname.startsWith('/api/')) {
            cache.delete(key);
          }
        });
      });
    });
  }
});

// Fetch event - cache-first strategy for API, network-first for navigation
self.addEventListener('fetch', (event) => {
  const { request } = event;
  const url = new URL(request.url);

  // Skip cross-origin requests
  if (url.origin !== location.origin) {
    return;
  }

  // API requests
  if (url.pathname.startsWith('/api/')) {
    // For mutations (POST, PUT, DELETE), always use network and invalidate cache
    if (request.method !== 'GET') {
      event.respondWith(
        fetch(request).then(async (response) => {
          // If mutation was successful, invalidate related cache entries
          if (response && response.ok) {
            const cache = await caches.open(API_CACHE);
            const keys = await cache.keys();

            // Delete all cached API responses to ensure fresh data
            // This is aggressive but ensures data consistency
            await Promise.all(
              keys.map(key => {
                const keyUrl = new URL(key.url);
                if (keyUrl.pathname.startsWith('/api/')) {
                  return cache.delete(key);
                }
              })
            );
          }
          return response;
        }).catch((error) => {
          console.error('[ServiceWorker] Mutation failed:', error);
          throw error;
        })
      );
      return;
    }

    // For GET requests, use cache-first with background update
    event.respondWith(
      caches.match(request).then((cachedResponse) => {
        // Return cached response immediately if available
        if (cachedResponse) {
          // Background update: fetch and update cache
          fetch(request).then((response) => {
            if (response && response.status === 200) {
              caches.open(API_CACHE).then((cache) => {
                cache.put(request, response.clone());
              });
            }
          }).catch(() => {
            // Network error, keep using cache
          });
          return cachedResponse;
        }

        // No cache, try network
        return fetch(request).then((response) => {
          if (!response || response.status !== 200) {
            return response;
          }

          // Cache successful GET response
          const responseToCache = response.clone();
          caches.open(API_CACHE).then((cache) => {
            cache.put(request, responseToCache);
          });

          return response;
        }).catch(() => {
          // Network failed and no cache
          return new Response(JSON.stringify({ error: 'Offline and no cached data' }), {
            status: 503,
            headers: { 'Content-Type': 'application/json' }
          });
        });
      })
    );
    return;
  }

  // For navigation requests, use network-first
  if (request.mode === 'navigate') {
    event.respondWith(
      fetch(request).catch(() => {
        return caches.match('/index.html');
      })
    );
    return;
  }

  // For other requests (JS, CSS, images), use cache-first
  event.respondWith(
    caches.match(request).then((cachedResponse) => {
      if (cachedResponse) {
        return cachedResponse;
      }

      return fetch(request).then((response) => {
        if (!response || response.status !== 200) {
          return response;
        }

        const responseToCache = response.clone();
        caches.open(RUNTIME_CACHE).then((cache) => {
          cache.put(request, responseToCache);
        });

        return response;
      });
    })
  );
});

// Background sync for pending mutations
self.addEventListener('sync', (event) => {
  if (event.tag === 'sync-mutations') {
    event.waitUntil(syncPendingMutations());
  }
});

async function syncPendingMutations() {
  // Get pending mutations from IndexedDB
  const db = await openDB();
  const mutations = await db.getAll('pending-mutations');

  for (const mutation of mutations) {
    try {
      const response = await fetch(mutation.url, {
        method: mutation.method,
        headers: mutation.headers,
        body: mutation.body,
        credentials: 'include'
      });

      if (response.ok) {
        // Remove from pending queue
        await db.delete('pending-mutations', mutation.id);

        // Notify clients about successful sync
        const clients = await self.clients.matchAll();
        clients.forEach(client => {
          client.postMessage({
            type: 'MUTATION_SYNCED',
            mutation: mutation
          });
        });
      }
    } catch (error) {
      console.error('Failed to sync mutation:', error);
    }
  }
}

// Simple IndexedDB wrapper for pending mutations
function openDB() {
  return new Promise((resolve, reject) => {
    const request = indexedDB.open('batalj-offline', 1);

    request.onerror = () => reject(request.error);
    request.onsuccess = () => resolve(request.result);

    request.onupgradeneeded = (event) => {
      const db = event.target.result;
      if (!db.objectStoreNames.contains('pending-mutations')) {
        db.createObjectStore('pending-mutations', { keyPath: 'id', autoIncrement: true });
      }
    };
  });
}
