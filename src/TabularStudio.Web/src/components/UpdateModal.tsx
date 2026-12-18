import React, { useEffect, useState } from 'react';
import {
  X,
  ArrowUpCircle,
  RefreshCw,
  Download,
  CheckCircle2,
  AlertTriangle,
  ExternalLink,
  ShieldCheck,
  FolderOpen,
  RotateCcw,
} from 'lucide-react';
import { api, type AppUpdateStatus } from '../api/client';
import { useI18n } from '../i18n/I18nContext';

const AUTO_CHECK_KEY = 'tabularstudio.autoCheckUpdates';
const INCLUDE_PRE_KEY = 'tabularstudio.includePrerelease';

function formatBytes(bytes: number): string {
  if (!bytes || bytes <= 0) return '0 B';
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

export const UpdateModal: React.FC<{
  initialStatus: AppUpdateStatus | null;
  onStatusChange: (status: AppUpdateStatus) => void;
  onClose: () => void;
  onToast: (msg: string) => void;
}> = ({ initialStatus, onStatusChange, onClose, onToast }) => {
  const { locale } = useI18n();
  const isZh = locale === 'zh-CN';

  const [status, setStatus] = useState<AppUpdateStatus | null>(initialStatus);
  const [autoCheck, setAutoCheck] = useState<boolean>(() => {
    try {
      return localStorage.getItem(AUTO_CHECK_KEY) !== 'false';
    } catch {
      return true;
    }
  });
  const [includePrerelease, setIncludePrerelease] = useState<boolean>(() => {
    try {
      return localStorage.getItem(INCLUDE_PRE_KEY) === 'true';
    } catch {
      return false;
    }
  });
  const [applyingMsg, setApplyingMsg] = useState('');
  const [localError, setLocalError] = useState('');

  const syncStatus = (next: AppUpdateStatus) => {
    setStatus(next);
    onStatusChange(next);
  };

  const handleCheck = async (preOverride?: boolean) => {
    setLocalError('');
    const usePre = preOverride ?? includePrerelease;
    try {
      setStatus((prev) => (prev ? { ...prev, state: 'Checking', errorMessage: null } : prev));
      const res = await api.checkForUpdates(usePre);
      syncStatus(res);
    } catch (e) {
      setLocalError(e instanceof Error ? e.message : String(e));
    }
  };

  // Load status on open; if never checked yet, check GitHub Releases automatically
  useEffect(() => {
    let active = true;
    api
      .getUpdateStatus()
      .then((s) => {
        if (!active) return;
        syncStatus(s);
        if (s.state === 'Idle') {
          void handleCheck();
        }
      })
      .catch((e) => {
        if (active) setLocalError(e instanceof Error ? e.message : String(e));
      });
    return () => {
      active = false;
    };
  }, []);

  // Poll live download / verification progress only while active
  useEffect(() => {
    if (!status) return;
    if (status.state !== 'Downloading' && status.state !== 'Verifying' && status.state !== 'Checking') return;

    const timer = window.setInterval(() => {
      api
        .getUpdateStatus()
        .then((next) => syncStatus(next))
        .catch(() => {});
    }, 400);

    return () => window.clearInterval(timer);
  }, [status?.state]);

  const handleStartDownload = async () => {
    setLocalError('');
    try {
      const next = await api.startUpdateDownload();
      syncStatus(next);
    } catch (e) {
      setLocalError(e instanceof Error ? e.message : String(e));
    }
  };

  const handleCancelDownload = async () => {
    try {
      const next = await api.cancelUpdateDownload();
      syncStatus(next);
    } catch (e) {
      setLocalError(e instanceof Error ? e.message : String(e));
    }
  };

  const handleApplyUpdate = async () => {
    setLocalError('');
    try {
      const res = await api.applyUpdate();
      syncStatus(res.status);
      setApplyingMsg(res.message);
      onToast(res.message);
    } catch (e) {
      setLocalError(e instanceof Error ? e.message : String(e));
    }
  };

  const handleOpenDownloadDir = async () => {
    try {
      const res = await api.openUpdateDownloadDir();
      onToast(isZh ? `已打开目录：${res.path}` : `Opened folder: ${res.path}`);
    } catch (e) {
      setLocalError(e instanceof Error ? e.message : String(e));
    }
  };

  const toggleAutoCheck = (checked: boolean) => {
    setAutoCheck(checked);
    try {
      localStorage.setItem(AUTO_CHECK_KEY, checked ? 'true' : 'false');
    } catch { /* ignore */ }
  };

  const toggleIncludePre = (checked: boolean) => {
    setIncludePrerelease(checked);
    try {
      localStorage.setItem(INCLUDE_PRE_KEY, checked ? 'true' : 'false');
    } catch { /* ignore */ }
    void handleCheck(checked);
  };

  const isBusy = status?.state === 'Checking' || status?.state === 'Downloading' || status?.state === 'Verifying' || status?.state === 'Applying';
  const releasesPageUrl = status?.releaseUrl || `https://github.com/${status?.repository || 'xiaochong444/tabular-studio'}/releases`;
  const effectiveError = localError || status?.errorMessage || '';

  return (
    <div className="modal-backdrop" onClick={onClose}>
      <div className="modal-card" style={{ width: 620, maxHeight: '86vh' }} onClick={(e) => e.stopPropagation()}>
        <div className="panel-header">
          <span style={{ display: 'inline-flex', alignItems: 'center', gap: 7 }}>
            <ArrowUpCircle size={15} color="#2ea8ff" />
            {isZh ? '软件更新（GitHub Releases）' : 'Software Update (GitHub Releases)'}
          </span>
          <button className="btn-ghost" style={{ border: 'none', cursor: 'pointer' }} onClick={onClose}>
            <X size={16} />
          </button>
        </div>

        <div className="modal-body" style={{ overflowY: 'auto', gap: 12 }}>
          {/* Version & Environment Summary */}
          <div
            style={{
              display: 'flex',
              alignItems: 'center',
              justifyContent: 'space-between',
              flexWrap: 'wrap',
              gap: 8,
              padding: '9px 12px',
              borderRadius: 6,
              background: 'var(--bg-canvas)',
              border: '1px solid var(--border)',
              fontSize: 12.5,
            }}
          >
            <div style={{ display: 'inline-flex', alignItems: 'center', gap: 8 }}>
              <span style={{ color: 'var(--text-secondary)' }}>{isZh ? '当前版本' : 'Current Version'}:</span>
              <span className="mono" style={{ fontWeight: 700, color: '#79c0ff', fontSize: 13 }}>
                v{status?.currentVersion ?? '...'}
              </span>
              <span
                style={{
                  fontSize: 11,
                  padding: '2px 7px',
                  borderRadius: 10,
                  background: status?.canAutoApply ? 'rgba(63, 185, 80, 0.14)' : 'rgba(139, 148, 158, 0.15)',
                  border: `1px solid ${status?.canAutoApply ? 'rgba(63, 185, 80, 0.4)' : 'var(--border)'}`,
                  color: status?.canAutoApply ? '#7ee787' : 'var(--text-secondary)',
                }}
              >
                {status?.canAutoApply
                  ? (isZh ? '绿色免安装版 · 独立升级程序就绪' : 'Portable Desktop · Standalone Updater Ready')
                  : (isZh ? 'Web/开发模式 · 支持检查与下载校验' : 'Web/Dev · Check & Download Ready')}
              </span>
            </div>
            <span className="mono" style={{ fontSize: 11.5, color: 'var(--text-muted)' }}>
              {status?.repository || 'xiaochong444/tabular-studio'}
            </span>
          </div>

          {/* Primary Status Banner */}
          {status?.state === 'Checking' && (
            <div style={{ display: 'flex', alignItems: 'center', gap: 8, padding: '12px 14px', borderRadius: 6, background: 'rgba(46, 168, 255, 0.08)', border: '1px solid rgba(46, 168, 255, 0.35)', fontSize: 13 }}>
              <RefreshCw size={15} color="#2ea8ff" style={{ animation: 'spin 1s linear infinite' }} />
              <span>{isZh ? '正在从 GitHub Releases 检查最新版本...' : 'Checking GitHub Releases for updates...'}</span>
            </div>
          )}

          {status?.state === 'UpToDate' && (
            <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 10, padding: '12px 14px', borderRadius: 6, background: 'rgba(63, 185, 80, 0.10)', border: '1px solid rgba(63, 185, 80, 0.38)' }}>
              <div style={{ display: 'flex', alignItems: 'center', gap: 9 }}>
                <CheckCircle2 size={18} color="#3fb950" style={{ flexShrink: 0 }} />
                <div>
                  <div style={{ fontWeight: 600, fontSize: 13, color: '#7ee787' }}>
                    {isZh ? `当前已是最新版本 (v${status.currentVersion})` : `You're up to date (v${status.currentVersion})`}
                  </div>
                  <div style={{ fontSize: 11.5, color: 'var(--text-secondary)', marginTop: 2 }}>
                    {status.latestVersion
                      ? (isZh ? `GitHub 最新正式版本：v${status.latestVersion}` : `Latest GitHub release: v${status.latestVersion}`)
                      : (isZh ? '未发现更高版本。' : 'No newer release found.')}
                    {status.lastCheckedUtc ? ` · ${new Date(status.lastCheckedUtc).toLocaleTimeString()}` : ''}
                  </div>
                </div>
              </div>
            </div>
          )}

          {status && status.updateAvailable && status.state !== 'Checking' && (
            <div style={{ display: 'flex', flexDirection: 'column', gap: 10, padding: '12px 14px', borderRadius: 6, background: 'rgba(46, 168, 255, 0.10)', border: '1px solid rgba(46, 168, 255, 0.42)' }}>
              <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8, flexWrap: 'wrap' }}>
                <div style={{ display: 'inline-flex', alignItems: 'center', gap: 8 }}>
                  <ArrowUpCircle size={18} color="#2ea8ff" />
                  <span style={{ fontWeight: 700, fontSize: 14, color: '#a5d6ff' }}>
                    {isZh ? `发现新版本 v${status.latestVersion}` : `New Version Available: v${status.latestVersion}`}
                  </span>
                  {status.isPrerelease && (
                    <span style={{ fontSize: 10.5, padding: '1px 6px', borderRadius: 3, background: 'rgba(210,153,34,0.2)', color: '#f2cc60' }}>
                      Pre-release
                    </span>
                  )}
                </div>
                <span className="mono" style={{ fontSize: 12, color: 'var(--text-secondary)' }}>
                  v{status.currentVersion} → v{status.latestVersion}
                </span>
              </div>

              <div style={{ display: 'flex', flexWrap: 'wrap', gap: 12, fontSize: 12, color: 'var(--text-secondary)' }}>
                {status.assetName && (
                  <span>
                    {isZh ? '安装包：' : 'Package: '}
                    <span className="mono" style={{ color: 'var(--text-primary)' }}>{status.assetName}</span>
                    {status.assetSizeBytes > 0 ? ` (${formatBytes(status.assetSizeBytes)})` : ''}
                  </span>
                )}
                {status.publishedAt && (
                  <span>
                    {isZh ? '发布时间：' : 'Published: '}
                    {new Date(status.publishedAt).toLocaleString()}
                  </span>
                )}
              </div>

              {/* Download & Verification Progress */}
              {(status.state === 'Downloading' || status.state === 'Verifying' || status.state === 'ReadyToInstall' || status.state === 'Applying') && (
                <div style={{ display: 'flex', flexDirection: 'column', gap: 6, padding: '9px 10px', borderRadius: 5, background: 'var(--bg-canvas)', border: '1px solid var(--border)' }}>
                  <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: 12 }}>
                    <span style={{ fontWeight: 600, color: status.state === 'ReadyToInstall' ? '#7ee787' : '#79c0ff' }}>
                      {status.state === 'Downloading'
                        ? (isZh ? `正在下载更新包... ${status.progressPercent.toFixed(1)}%` : `Downloading update... ${status.progressPercent.toFixed(1)}%`)
                        : status.state === 'Verifying'
                          ? (isZh ? '正在执行 SHA256 校验并解压暂存...' : 'Verifying SHA256 checksum & extracting...')
                          : status.state === 'Applying'
                            ? (isZh ? '正在应用更新并准备重启...' : 'Applying update & restarting...')
                            : (isZh ? '✓ 下载并校验完成，可立即安装' : '✓ Downloaded & verified — ready to install')}
                    </span>
                    <span className="mono" style={{ color: 'var(--text-muted)', fontSize: 11.5 }}>
                      {status.state === 'Downloading'
                        ? `${formatBytes(status.downloadedBytes)} / ${formatBytes(status.totalBytes)}${status.speedBytesPerSec > 0 ? ` · ${formatBytes(status.speedBytesPerSec)}/s` : ''}`
                        : status.sha256Verified
                          ? 'SHA256 OK'
                          : ''}
                    </span>
                  </div>
                  <div style={{ height: 6, borderRadius: 3, background: 'rgba(255,255,255,0.08)', overflow: 'hidden' }}>
                    <div
                      style={{
                        height: '100%',
                        width: `${Math.max(2, Math.min(100, status.progressPercent))}%`,
                        background: status.state === 'ReadyToInstall' ? '#3fb950' : '#2ea8ff',
                        transition: 'width 0.25s ease',
                      }}
                    />
                  </div>
                  {status.sha256Verified && status.actualSha256 && (
                    <div style={{ display: 'inline-flex', alignItems: 'center', gap: 6, fontSize: 11.5, color: '#7ee787' }}>
                      <ShieldCheck size={13} />
                      <span>
                        {isZh ? 'SHA256 校验通过：' : 'SHA256 Verified: '}
                        <span className="mono">{status.actualSha256.slice(0, 16)}...</span>
                      </span>
                    </div>
                  )}
                  {status.state === 'ReadyToInstall' && status.canAutoApply && status.installDirectory && (
                    <div style={{ fontSize: 11.5, color: 'var(--text-secondary)', lineHeight: 1.5, marginTop: 2 }}>
                      {isZh
                        ? `点击下方按钮将退出主程序并由独立升级程序 (TabularStudio.Updater.exe) 原地覆盖目录 ${status.installDirectory}（失败自动回滚），完成后自动重启新版并清理 .update 临时目录。`
                        : `Clicking below will exit the app and launch standalone TabularStudio.Updater.exe to overwrite ${status.installDirectory} (with automatic rollback on failure), then relaunch and clean up .update.`}
                    </div>
                  )}
                  {status.state === 'ReadyToInstall' && !status.canAutoApply && status.downloadedZipPath && (
                    <div style={{ fontSize: 11.5, color: 'var(--text-secondary)', lineHeight: 1.5, marginTop: 2 }}>
                      {isZh
                        ? `当前运行于 Web/开发模式，更新包已下载并校验保存至：${status.downloadedZipPath}。运行免安装桌面版 TabularStudio.exe 时会直接下载至当前程序目录 .update 并由独立升级程序 TabularStudio.Updater.exe 自动覆盖升级。`
                        : `Running in Web/Dev mode. Verified package saved at: ${status.downloadedZipPath}. Portable TabularStudio.exe downloads into <AppDir>\\.update and launches TabularStudio.Updater.exe to overwrite in place.`}
                    </div>
                  )}
                </div>
              )}

              {applyingMsg && (
                <div style={{ fontSize: 12.5, color: '#7ee787', fontWeight: 600 }}>
                  {applyingMsg}
                </div>
              )}
            </div>
          )}

          {effectiveError && (
            <div style={{ display: 'flex', alignItems: 'flex-start', gap: 8, padding: '9px 12px', borderRadius: 6, background: 'rgba(248, 81, 73, 0.10)', border: '1px solid rgba(248, 81, 73, 0.38)', color: '#ff7b72', fontSize: 12.5, lineHeight: 1.5 }}>
              <AlertTriangle size={15} style={{ flexShrink: 0, marginTop: 2 }} />
              <span>{effectiveError}</span>
            </div>
          )}

          {/* Release Notes Preview */}
          {status?.releaseNotes && (
            <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
              <div style={{ fontSize: 12, fontWeight: 600, color: 'var(--text-secondary)' }}>
                {isZh ? `更新日志 (${status.releaseTag || `v${status.latestVersion}`})` : `Release Notes (${status.releaseTag || `v${status.latestVersion}`})`}
              </div>
              <pre
                style={{
                  margin: 0,
                  maxHeight: 210,
                  overflowY: 'auto',
                  padding: '10px 12px',
                  borderRadius: 6,
                  background: 'var(--bg-canvas)',
                  border: '1px solid var(--border)',
                  fontSize: 12,
                  lineHeight: 1.55,
                  color: 'var(--text-primary)',
                  whiteSpace: 'pre-wrap',
                  wordBreak: 'break-word',
                  fontFamily: 'inherit',
                }}
              >
                {status.releaseNotes}
              </pre>
            </div>
          )}

          {/* Auto-Update Preferences */}
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: 16, padding: '8px 11px', borderRadius: 6, background: 'var(--bg-canvas)', border: '1px solid var(--border)', fontSize: 12 }}>
            <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, cursor: 'pointer' }}>
              <input type="checkbox" checked={autoCheck} onChange={(e) => toggleAutoCheck(e.target.checked)} />
              <span>{isZh ? '启动时自动检查新版本' : 'Automatically check on startup'}</span>
            </label>
            <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, cursor: 'pointer' }}>
              <input type="checkbox" checked={includePrerelease} disabled={isBusy} onChange={(e) => toggleIncludePre(e.target.checked)} />
              <span>{isZh ? '包含预发布版本 (Pre-release)' : 'Include pre-releases'}</span>
            </label>
          </div>
        </div>

        <div className="modal-footer" style={{ justifyContent: 'space-between' }}>
          <a
            href={releasesPageUrl}
            target="_blank"
            rel="noreferrer"
            className="btn"
            style={{ textDecoration: 'none' }}
          >
            <ExternalLink size={13} /> {isZh ? '查看 GitHub Release' : 'View on GitHub'}
          </a>

          <div style={{ display: 'inline-flex', gap: 8 }}>
            <button className="btn" disabled={isBusy} onClick={() => void handleCheck()}>
              <RefreshCw size={13} /> {isZh ? '重新检查' : 'Check Now'}
            </button>

            {status?.state === 'Downloading' && (
              <button className="btn btn-danger" onClick={() => void handleCancelDownload()}>
                {isZh ? '取消下载' : 'Cancel Download'}
              </button>
            )}

            {status && status.updateAvailable && status.downloadUrl && (status.state === 'UpdateAvailable' || status.state === 'Error') && (
              <button className="btn btn-primary" onClick={() => void handleStartDownload()}>
                <Download size={13} /> {isZh ? '立即下载更新' : 'Download Update'}
              </button>
            )}

            {status?.state === 'ReadyToInstall' && status.canAutoApply && (
              <button
                className="btn btn-primary"
                style={{ background: '#238636', borderColor: '#2ea043' }}
                onClick={() => void handleApplyUpdate()}
              >
                <RotateCcw size={13} /> {isZh ? '立即重启并安装更新' : 'Restart & Install Update'}
              </button>
            )}

            {status?.state === 'ReadyToInstall' && !status.canAutoApply && (
              <button className="btn btn-primary" onClick={() => void handleOpenDownloadDir()}>
                <FolderOpen size={13} /> {isZh ? '打开下载目录' : 'Open Download Folder'}
              </button>
            )}

            <button className="btn" onClick={onClose}>
              {isZh ? '关闭' : 'Close'}
            </button>
          </div>
        </div>
      </div>
    </div>
  );
};
