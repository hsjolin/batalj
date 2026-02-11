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

// Fetch event - network-first for API, cache-first for static assets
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

    // For GET requests, use network-first with cache fallback
    event.respondWith(
      fetch(request).then((response) => {
        if (response && response.status === 200) {
          const responseToCache = response.clone();
          caches.open(API_CACHE).then((cache) => {
            cache.put(request, responseToCache);
          });
        }
        return response;
      }).catch(() => {
        // Network failed, try cache
        return caches.match(request).then((cachedResponse) => {
          if (cachedResponse) {
            return cachedResponse;
          }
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
