import { useRef, useState } from 'react';
import {
  Cloud,
  DatabaseBackup,
  Download,
  Lock,
  RefreshCw,
  Share,
  Trash2,
  Upload,
} from 'lucide-react';
import type { BackupInspectResult } from '../core/backupCodec';
import type { ThemeMode } from '../core/types';
import { isNativeIosApp } from '../native/liveActivityBridge';
import { useAppStore, type InAppIslandMode } from '../state/AppStoreContext';
import { hapticComplete, hapticSnap, hapticTap } from '../utils/haptics';
import { BottomSheet } from '../components/ui/BottomSheet';
import { ConfirmDialog } from '../components/ui/ConfirmDialog';

interface SettingsSheetProps {
  open: boolean;
  onClose: () => void;
}

export function SettingsSheet({ open, onClose }: SettingsSheetProps) {
  const store = useAppStore();
  const fileRef = useRef<HTMLInputElement | null>(null);

  // Backup export state
  const [includeCloud, setIncludeCloud] = useState(false);
  const [exportPwd, setExportPwd] = useState('');
  const [exportStatus, setExportStatus] = useState<string | null>(null);

  // Backup import state
  const [pendingFile, setPendingFile] = useState<File | null>(null);
  const [pendingInspect, setPendingInspect] = useState<BackupInspectResult | null>(null);
  const [importPwd, setImportPwd] = useState('');
  const [importError, setImportError] = useState<string | null>(null);

  // Cloud test state
  const [cloudMsg, setCloudMsg] = useState<{ ok: boolean; text: string } | null>(null);
  const [testingCloud, setTestingCloud] = useState(false);

  // Danger confirm
  const [confirmClear, setConfirmClear] = useState(false);

  const handleExport = async () => {
    setExportStatus(null);
    try {
      const { bytes, fileName } = await store.exportBackupZip(includeCloud, exportPwd);
      const copy = new Uint8Array(bytes.byteLength);
      copy.set(bytes);
      const blob = new Blob([copy], { type: 'application/zip' });
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = fileName;
      document.body.appendChild(a);
      a.click();
      a.remove();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
      hapticComplete();
      setExportStatus(`已导出 ${fileName}`);
      setExportPwd('');
    } catch (err) {
      setExportStatus(err instanceof Error ? err.message : '导出失败');
    }
  };

  const handleFilePicked = async (file: File) => {
    setImportError(null);
    setPendingFile(file);
    setImportPwd('');
    try {
      const res = await store.inspectBackupFile(file);
      setPendingInspect(res);
    } catch (err) {
      setPendingInspect(null);
      setImportError(err instanceof Error ? err.message : '解析失败');
    }
  };

  const handleUnlockImport = async () => {
    if (!pendingFile) return;
    setImportError(null);
    try {
      const res = await store.inspectBackupFile(pendingFile, importPwd);
      setPendingInspect(res);
    } catch (err) {
      setImportError(err instanceof Error ? err.message : '解密失败');
    }
  };

  const handleTestCloud = async () => {
    setTestingCloud(true);
    setCloudMsg(null);
    const res = await store.testCloud();
    setCloudMsg({ ok: res.ok, text: res.message });
    setTestingCloud(false);
  };

  return (
    <>
      <BottomSheet
        open={open}
        onClose={onClose}
        title="设置与同步"
        height="90dvh"
        rightAction={
          <button onClick={onClose} style={{ fontSize: 15, fontWeight: 660, color: 'var(--accent)' }}>
            完成
          </button>
        }
      >
        <div style={{ display: 'flex', flexDirection: 'column', gap: 18 }}>
          {/* iPhone Install Guide */}
          <div
            className="glass-surface"
            style={{
              borderRadius: 16,
              padding: '13px 14px',
              background: 'linear-gradient(135deg, var(--accent-tint) 0%, rgba(136,192,208,0.12) 100%)',
              borderColor: 'rgba(82,124,230,0.28)',
              display: 'flex',
              gap: 11,
              alignItems: 'flex-start',
            }}
          >
            <span
              style={{
                width: 34,
                height: 34,
                borderRadius: 10,
                background: 'var(--accent)',
                color: '#fff',
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'center',
                flexShrink: 0,
              }}
            >
              <Share size={16} />
            </span>
            <div>
              <div style={{ fontSize: 13.5, fontWeight: 660, color: 'var(--text-primary)' }}>安装到 iPhone 主屏幕</div>
              <div style={{ fontSize: 12, lineHeight: 1.5, color: 'var(--text-secondary)', marginTop: 2 }}>
                在 Safari 点击底部「分享」图标，选择「添加到主屏幕」，即可隐藏浏览器地址栏，获得原生级全屏沉浸与离线持久化体验。
              </div>
            </div>
          </div>

          {/* Appearance */}
          <div>
            <div className="ios-group-label">外观与偏好</div>
            <div className="ios-group">
              <div className="ios-group-row" style={{ flexDirection: 'column', alignItems: 'stretch', gap: 8 }}>
                <div style={{ fontSize: 14, fontWeight: 560 }}>主题模式</div>
                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 6, padding: 3, borderRadius: 12, background: 'var(--surface-3)' }}>
                  {([
                    { id: 'system', label: '跟随系统' },
                    { id: 'light', label: '浅色雪暴' },
                    { id: 'dark', label: '深色极夜' },
                  ] as Array<{ id: ThemeMode; label: string }>).map((m) => (
                    <button
                      key={m.id}
                      onClick={() => {
                        hapticTap();
                        store.updatePreferences({ themeMode: m.id });
                      }}
                      style={{
                        height: 32,
                        borderRadius: 9,
                        fontSize: 12.5,
                        fontWeight: store.preferences.themeMode === m.id ? 660 : 520,
                        background: store.preferences.themeMode === m.id ? 'var(--surface-2-solid)' : 'transparent',
                        color: store.preferences.themeMode === m.id ? 'var(--accent)' : 'var(--text-secondary)',
                        boxShadow: store.preferences.themeMode === m.id ? '0 1px 4px rgba(0,0,0,0.08)' : 'none',
                      }}
                    >
                      {m.label}
                    </button>
                  ))}
                </div>
              </div>
              <div className="ios-group-row">
                <div>
                  <div style={{ fontSize: 14.5, fontWeight: 560 }}>交互与专注提示音</div>
                  <div style={{ fontSize: 11.5, color: 'var(--text-tertiary)' }}>勾选完成、吸附与计时结束柔和提示</div>
                </div>
                <button
                  className={`ios-switch ${store.preferences.focusSoundEnabled ? 'on' : ''}`}
                  onClick={() => store.updatePreferences({ focusSoundEnabled: !store.preferences.focusSoundEnabled })}
                >
                  <span className="ios-switch-thumb" />
                </button>
              </div>
              <div className="ios-group-row">
                <div>
                  <div style={{ fontSize: 14.5, fontWeight: 560 }}>时间轴工作时段提亮</div>
                  <div style={{ fontSize: 11.5, color: 'var(--text-tertiary)' }}>08–12 / 14–18 / 20–22 柔和背景提示</div>
                </div>
                <button
                  className={`ios-switch ${store.preferences.workHoursEnabled ? 'on' : ''}`}
                  onClick={() => store.updatePreferences({ workHoursEnabled: !store.preferences.workHoursEnabled })}
                >
                  <span className="ios-switch-thumb" />
                </button>
              </div>
              {isNativeIosApp() && (
                <div className="ios-group-row">
                  <div>
                    <div style={{ fontSize: 14.5, fontWeight: 560 }}>iPhone 系统灵动岛与锁屏实时活动</div>
                    <div style={{ fontSize: 11.5, color: 'var(--text-tertiary)' }}>通过 ActivityKit 推送专注、时间轴与目标进度</div>
                  </div>
                  <button
                    className={`ios-switch ${store.nativeLiveActivityEnabled ? 'on' : ''}`}
                    onClick={() => {
                      hapticTap();
                      store.setNativeLiveActivityEnabled(!store.nativeLiveActivityEnabled);
                    }}
                  >
                    <span className="ios-switch-thumb" />
                  </button>
                </div>
              )}
              <div className="ios-group-row" style={{ flexDirection: 'column', alignItems: 'stretch', gap: 8 }}>
                <div>
                  <div style={{ fontSize: 14.5, fontWeight: 560 }}>应用内顶部灵动胶囊</div>
                  <div style={{ fontSize: 11.5, color: 'var(--text-tertiary)', marginTop: 2, lineHeight: 1.4 }}>
                    注：iPhone 系统硬件灵动岛（锁屏/桌面实时活动）需原生 iOS App（ActivityKit）支持
                  </div>
                </div>
                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 6, padding: 3, borderRadius: 12, background: 'var(--surface-3)' }}>
                  {([
                    { id: 'focus-only', label: '仅专注时' },
                    { id: 'always', label: '常驻显示' },
                    { id: 'off', label: '关闭' },
                  ] as Array<{ id: InAppIslandMode; label: string }>).map((opt) => (
                    <button
                      key={opt.id}
                      onClick={() => {
                        hapticTap();
                        store.setInAppIslandMode(opt.id);
                      }}
                      style={{
                        height: 32,
                        borderRadius: 9,
                        fontSize: 12.5,
                        fontWeight: store.inAppIslandMode === opt.id ? 660 : 520,
                        background: store.inAppIslandMode === opt.id ? 'var(--surface-2-solid)' : 'transparent',
                        color: store.inAppIslandMode === opt.id ? 'var(--accent)' : 'var(--text-secondary)',
                        boxShadow: store.inAppIslandMode === opt.id ? '0 1px 4px rgba(0,0,0,0.08)' : 'none',
                      }}
                    >
                      {opt.label}
                    </button>
                  ))}
                </div>
              </div>
            </div>
          </div>

          {/* Cloud Sync (WebDAV / S3) */}
          <div>
            <div className="ios-group-label" style={{ display: 'flex', alignItems: 'center', gap: 5 }}>
              <Cloud size={12} /> 多设备同步（WebDAV / S3）
            </div>
            <div className="ios-group">
              <div className="ios-group-row">
                <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 6, width: '100%', padding: 3, borderRadius: 11, background: 'var(--surface-3)' }}>
                  {(['webdav', 's3'] as const).map((p) => (
                    <button
                      key={p}
                      onClick={() => store.updateCloudSync({ syncProvider: p })}
                      style={{
                        height: 30,
                        borderRadius: 8,
                        fontSize: 12.5,
                        fontWeight: store.cloudSync.syncProvider === p ? 660 : 520,
                        background: store.cloudSync.syncProvider === p ? 'var(--surface-2-solid)' : 'transparent',
                        color: store.cloudSync.syncProvider === p ? 'var(--accent)' : 'var(--text-secondary)',
                      }}
                    >
                      {p === 'webdav' ? 'WebDAV（坚果云等）' : 'S3 兼容存储'}
                    </button>
                  ))}
                </div>
              </div>

              {store.cloudSync.syncProvider === 'webdav' ? (
                <>
                  <div className="ios-group-row">
                    <input
                      type="url"
                      value={store.cloudSync.webDavUrl}
                      onChange={(e) => store.updateCloudSync({ webDavUrl: e.target.value })}
                      placeholder="https://dav.jianguoyun.com/dav/"
                      style={{ width: '100%', background: 'none', border: 'none', outline: 'none' }}
                    />
                  </div>
                  <div className="ios-group-row">
                    <input
                      type="text"
                      value={store.cloudSync.webDavUser}
                      onChange={(e) => store.updateCloudSync({ webDavUser: e.target.value })}
                      placeholder="账号 / 邮箱"
                      style={{ width: '100%', background: 'none', border: 'none', outline: 'none' }}
                    />
                  </div>
                  <div className="ios-group-row">
                    <input
                      type="password"
                      value={store.cloudSync.webDavPassword}
                      onChange={(e) => store.updateCloudSync({ webDavPassword: e.target.value })}
                      placeholder="应用专属密码"
                      style={{ width: '100%', background: 'none', border: 'none', outline: 'none' }}
                    />
                  </div>
                </>
              ) : (
                <>
                  <div className="ios-group-row">
                    <input
                      type="url"
                      value={store.cloudSync.s3Endpoint}
                      onChange={(e) => store.updateCloudSync({ s3Endpoint: e.target.value })}
                      placeholder="Endpoint（如 https://oss-cn-hangzhou.aliyuncs.com）"
                      style={{ width: '100%', background: 'none', border: 'none', outline: 'none' }}
                    />
                  </div>
                  <div className="ios-group-row">
                    <input
                      type="text"
                      value={store.cloudSync.s3Bucket}
                      onChange={(e) => store.updateCloudSync({ s3Bucket: e.target.value })}
                      placeholder="Bucket 名称"
                      style={{ width: '100%', background: 'none', border: 'none', outline: 'none' }}
                    />
                  </div>
                  <div className="ios-group-row">
                    <input
                      type="text"
                      value={store.cloudSync.s3AccessKeyId}
                      onChange={(e) => store.updateCloudSync({ s3AccessKeyId: e.target.value })}
                      placeholder="Access Key ID"
                      style={{ width: '100%', background: 'none', border: 'none', outline: 'none' }}
                    />
                  </div>
                  <div className="ios-group-row">
                    <input
                      type="password"
                      value={store.cloudSync.s3AccessKeySecret}
                      onChange={(e) => store.updateCloudSync({ s3AccessKeySecret: e.target.value })}
                      placeholder="Access Key Secret"
                      style={{ width: '100%', background: 'none', border: 'none', outline: 'none' }}
                    />
                  </div>
                </>
              )}

              <div className="ios-group-row" style={{ gap: 8 }}>
                <button className="pill-btn" style={{ flex: 1, height: 36 }} onClick={() => void handleTestCloud()} disabled={testingCloud}>
                  {testingCloud ? '测试中…' : '测试连接'}
                </button>
                <button
                  className="pill-btn active"
                  style={{ flex: 1, height: 36 }}
                  disabled={!store.hasCloudConfig || store.syncing}
                  onClick={() => void store.triggerSyncNow()}
                >
                  <RefreshCw size={13} className={store.syncing ? 'spin' : undefined} />
                  {store.syncing ? '同步中' : '立即同步'}
                </button>
              </div>
              {cloudMsg && (
                <div className="ios-group-row" style={{ fontSize: 12.5, color: cloudMsg.ok ? 'var(--success)' : 'var(--danger)' }}>
                  {cloudMsg.text}
                </div>
              )}
              {store.lastSyncedAt && (
                <div className="ios-group-row tnum" style={{ fontSize: 11.5, color: 'var(--text-tertiary)' }}>
                  <span>上次同步：{new Date(store.lastSyncedAt).toLocaleString()}</span>
                  <span>ID: {store.deviceId}</span>
                </div>
              )}
            </div>
          </div>

          {/* Backup v2 (.daynew.zip) */}
          <div>
            <div className="ios-group-label" style={{ display: 'flex', alignItems: 'center', gap: 5 }}>
              <DatabaseBackup size={12} /> 备份与跨端互导（.daynew.zip v2）
            </div>
            <div className="ios-group">
              <div className="ios-group-row">
                <div>
                  <div style={{ fontSize: 14, fontWeight: 560 }}>包含云备份凭据并加密</div>
                  <div style={{ fontSize: 11.5, color: 'var(--text-tertiary)' }}>AES-256-GCM 加密，需至少 8 位密码</div>
                </div>
                <button
                  className={`ios-switch ${includeCloud ? 'on' : ''}`}
                  onClick={() => setIncludeCloud((v) => !v)}
                >
                  <span className="ios-switch-thumb" />
                </button>
              </div>
              {includeCloud && (
                <div className="ios-group-row">
                  <Lock size={14} style={{ color: 'var(--accent)', flexShrink: 0 }} />
                  <input
                    type="password"
                    value={exportPwd}
                    onChange={(e) => setExportPwd(e.target.value)}
                    placeholder="设置至少 8 位加密密码"
                    style={{ width: '100%', background: 'none', border: 'none', outline: 'none' }}
                  />
                </div>
              )}
              <div className="ios-group-row" style={{ gap: 8 }}>
                <button className="pill-btn accent-soft" style={{ flex: 1, height: 38 }} onClick={() => void handleExport()}>
                  <Download size={14} /> 导出备份
                </button>
                <button className="pill-btn" style={{ flex: 1, height: 38 }} onClick={() => fileRef.current?.click()}>
                  <Upload size={14} /> 导入备份
                </button>
                <input
                  ref={fileRef}
                  type="file"
                  accept=".zip,.json"
                  style={{ display: 'none' }}
                  onChange={(e) => {
                    const f = e.target.files?.[0];
                    if (f) void handleFilePicked(f);
                    e.target.value = '';
                  }}
                />
              </div>
              {exportStatus && (
                <div className="ios-group-row" style={{ fontSize: 12.5, color: 'var(--accent)' }}>
                  {exportStatus}
                </div>
              )}
              {importError && (
                <div className="ios-group-row" style={{ fontSize: 12.5, color: 'var(--danger)' }}>
                  {importError}
                </div>
              )}

              {/* Import Password Prompt */}
              {pendingInspect?.kind === 'needs-password' && (
                <div className="ios-group-row" style={{ flexDirection: 'column', alignItems: 'stretch', gap: 8 }}>
                  <div style={{ fontSize: 12.5, fontWeight: 600 }}>检测到加密备份包，请输入密码解锁：</div>
                  <div style={{ display: 'flex', gap: 8 }}>
                    <input
                      type="password"
                      value={importPwd}
                      onChange={(e) => setImportPwd(e.target.value)}
                      placeholder="输入备份密码"
                      style={{ flex: 1, height: 36, padding: '0 10px', borderRadius: 9, background: 'var(--surface-3)', border: '1px solid var(--border-subtle)' }}
                    />
                    <button className="pill-btn active" style={{ height: 36 }} onClick={() => void handleUnlockImport()}>
                      解锁
                    </button>
                  </div>
                </div>
              )}

              {/* Import Preview */}
              {pendingInspect?.kind === 'ready' && (
                <div className="ios-group-row" style={{ flexDirection: 'column', alignItems: 'stretch', gap: 9 }}>
                  <div className="tnum" style={{ fontSize: 12.5, color: 'var(--text-secondary)' }}>
                    已解析 <strong>{pendingInspect.fileName}</strong>：{pendingInspect.dto.schedules.filter((s) => !s.del).length} 条日程 · {pendingInspect.dto.goals.filter((g) => !g.del).length} 个目标 · {pendingInspect.completions.length} 条完成记录
                  </div>
                  <div style={{ display: 'flex', gap: 8 }}>
                    <button
                      className="pill-btn active"
                      style={{ flex: 1, height: 36 }}
                      onClick={async () => {
                        await store.applyBackupImport(pendingInspect, 'merge');
                        setPendingInspect(null);
                        setPendingFile(null);
                      }}
                    >
                      按 ID 合并
                    </button>
                    <button
                      className="pill-btn"
                      style={{ flex: 1, height: 36, color: 'var(--danger)' }}
                      onClick={async () => {
                        await store.applyBackupImport(pendingInspect, 'overwrite');
                        setPendingInspect(null);
                        setPendingFile(null);
                      }}
                    >
                      覆盖当前数据
                    </button>
                  </div>
                </div>
              )}
            </div>
          </div>

          {/* Demo & Data management */}
          <div>
            <div className="ios-group-label">本地数据管理</div>
            <div className="ios-group">
              <button
                className="ios-group-row"
                style={{ width: '100%', textAlign: 'left', fontSize: 14.5, fontWeight: 560, color: 'var(--accent)' }}
                onClick={() => {
                  hapticSnap();
                  void store.reseedDemoData();
                }}
              >
                <span>重载精选演示数据</span>
                <span style={{ fontSize: 11.5, color: 'var(--text-tertiary)' }}>自动备份原数据</span>
              </button>
              <button
                className="ios-group-row"
                style={{ width: '100%', textAlign: 'left', fontSize: 14.5, fontWeight: 560, color: 'var(--danger)' }}
                onClick={() => setConfirmClear(true)}
              >
                <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
                  <Trash2 size={14} /> 清空全部本地数据
                </span>
              </button>
            </div>
            <div className="tnum" style={{ textAlign: 'center', fontSize: 11.5, color: 'var(--text-tertiary)', marginTop: 14 }}>
              日新 · DayNew iOS v1.0.0 · 兼容 Windows / Android v2 协议
            </div>
          </div>
        </div>
      </BottomSheet>

      <ConfirmDialog
        open={confirmClear}
        title="清空全部数据？"
        description="清空前会自动在本机 IndexedDB 留存一份快照，可随时通过导入备份恢复。"
        confirmLabel="确认清空"
        danger
        onConfirm={() => {
          setConfirmClear(false);
          void store.clearAllData();
        }}
        onCancel={() => setConfirmClear(false)}
      />
    </>
  );
}
