// Resolve from the module so / and /listen/ register the same project-level worker.
const workerUrl = new URL("../../service-worker.js", import.meta.url);
const localHosts = ["localhost", "127.0.0.1", "[::1]"];

let lastWorker = null;

function logWorkerState(worker) {
  const label = worker === lastWorker ? "Service Worker state:" : "Previous Service Worker state:";
  console.log(label, worker.state);
}

function trackWorker(worker) {
  // The initial registration and updatefound can report the same worker.
  if (!worker || worker === lastWorker) return;
  lastWorker = worker;
  console.log("Tracking new worker:", worker);
  logWorkerState(worker);
  worker.addEventListener("statechange", () => logWorkerState(worker));
}

async function registerServiceWorker({ verbose }) {
  try {
    const registration = await navigator.serviceWorker.register(workerUrl);
    if (!verbose) return;

    registration.addEventListener("updatefound", () => trackWorker(registration.installing));
    trackWorker(registration.installing ?? registration.waiting);
  } catch (error) {
    console.error("Service worker registration failed", error);
  }
}

if (window.isSecureContext && "serviceWorker" in navigator && !localHosts.includes(location.hostname)) {
  window.addEventListener("load", () => registerServiceWorker({ verbose: true }), { once: true });
}
