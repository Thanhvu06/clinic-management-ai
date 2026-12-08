const RELOAD_KEY = 'cc-chunk-reload-at';
// One automatic reload per window: a second failure inside it means the chunk is really gone, so show the error instead of looping.
export const CHUNK_RELOAD_WINDOW_MS = 10_000;

const CHUNK_ERROR_PATTERN = /Failed to fetch dynamically imported module|error loading dynamically imported module|Importing a module script failed|Unable to preload CSS|ChunkLoadError|Loading chunk [\w-]+ failed/i;

export function isChunkLoadError(error: unknown): boolean {
    const text = error instanceof Error ? `${error.name} ${error.message}` : String(error);
    return CHUNK_ERROR_PATTERN.test(text);
}

function readLastReload(): number {
    try {
        return Number(window.sessionStorage.getItem(RELOAD_KEY)) || 0;
    } catch {
        return 0;
    }
}

function markReload(now: number): boolean {
    try {
        window.sessionStorage.setItem(RELOAD_KEY, String(now));
        return true;
    } catch {
        return false;
    }
}

export async function loadWithReload<T>(load: () => Promise<T>): Promise<T> {
    try {
        return await load();
    } catch (error) {
        const now = Date.now();
        // A new deploy removes old hashed chunks; reloading fetches the new index.html and its chunk names.
        if (isChunkLoadError(error) && now - readLastReload() > CHUNK_RELOAD_WINDOW_MS && markReload(now)) {
            window.location.reload();
            return new Promise<T>(() => {});
        }
        throw error;
    }
}
