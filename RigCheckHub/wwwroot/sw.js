// Minimal service worker: makes the web app installable ("Zum Startbildschirm"), always loads live data.
self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', e => e.waitUntil(self.clients.claim()));
self.addEventListener('fetch', () => {});
