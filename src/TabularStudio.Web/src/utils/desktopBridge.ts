export type DesktopPickMode = 'open-file' | 'open-folder' | 'save-file' | 'save-folder';

export interface DesktopPickOptions {
  mode: DesktopPickMode;
  format?: string;
  initialPath?: string;
  defaultFileName?: string;
}

interface WebView2Bridge {
  postMessage: (msg: string) => void;
  addEventListener: (event: string, listener: (e: { data: unknown }) => void) => void;
  removeEventListener: (event: string, listener: (e: { data: unknown }) => void) => void;
}

function getWebView(): WebView2Bridge | null {
  if (typeof window === 'undefined') return null;
  const w = window as unknown as { chrome?: { webview?: WebView2Bridge } };
  return w.chrome?.webview ?? null;
}

export function isDesktopApp(): boolean {
  return (
    typeof window !== 'undefined' &&
    Boolean((window as unknown as { __TABULARSTUDIO_DESKTOP__?: boolean }).__TABULARSTUDIO_DESKTOP__)
  );
}

/**
 * Invokes a real modal Windows OpenFileDialog / SaveFileDialog / FolderBrowserDialog
 * hosted on the TabularStudio.exe WinForms UI thread. Returns null if cancelled or unavailable.
 */
export function pickNativePath(options: DesktopPickOptions): Promise<string | null> {
  const wv = getWebView();
  if (!isDesktopApp() || !wv) return Promise.resolve(null);

  const requestId = `pick_${Date.now()}_${Math.random().toString(36).slice(2, 8)}`;
  return new Promise<string | null>((resolve) => {
    const onMessage = (e: { data: unknown }) => {
      const payload = e.data as { type?: string; requestId?: string; path?: string | null } | null;
      if (!payload || payload.type !== 'dialog:result' || payload.requestId !== requestId) return;
      wv.removeEventListener('message', onMessage);
      resolve(payload.path ?? null);
    };
    wv.addEventListener('message', onMessage);
    wv.postMessage(
      JSON.stringify({
        type: 'dialog:pick',
        requestId,
        mode: options.mode,
        format: options.format ?? '',
        initialPath: options.initialPath ?? '',
        defaultFileName: options.defaultFileName ?? '',
      }),
    );
  });
}
