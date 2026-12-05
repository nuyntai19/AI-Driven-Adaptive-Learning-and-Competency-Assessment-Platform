export interface OpsCenter { centerId: string; centerName: string }
export interface AiUsageGroup { centerId?: string | null }
export interface PlatformAiUsageData { centers?: OpsCenter[] }
export interface OpsHeartbeat { processStartedAt: string; analysisWorkerAt: string | null; postProcessingWorkerAt: string | null; notificationWorkerAt: string | null; droppedCalls: number; bufferedCalls: number }
export interface OpsJob { jobId: string; centerId: string; status: string; retryCount: number; createdAt: string; availableAt: string; startedAt: string | null; leaseUntil: string | null; errorCode: string | null }
export interface PlatformOperationsData { capturedAt: string; databaseReachable: boolean; heartbeat: OpsHeartbeat; centers: OpsCenter[]; counts: {status: string; count: number}[]; oldestPendingSeconds: number | null; expiredLeases: number; jobs: OpsJob[]; alerts: {key: string; firstSeenAt: string; notifiedAt: string | null}[] }
export interface AiUsageGroup { day: string; provider: string; model: string; stage: string; calls: number; failedCalls: number; tokenReportedCalls: number; inputTokens: number | null; outputTokens: number | null; thinkingTokens: number | null; cachedTokens: number | null; totalTokens: number | null; pricedCalls: number; estimatedUsd: number | null; averageDurationMs: number }
export interface PlatformAiUsageData { fromUtc: string; toUtc: string; recordingStartedAt: string | null; droppedCallsSinceProcessStart: number; processStartedAt: string; groups: AiUsageGroup[] }
export interface BackupObservation { status: string; lastAttemptAt: string | null; lastSuccessAt: string | null; bytes: number | null; sha256: string | null; lastRestoreVerifiedAt: string | null; restoreVerifiedSha256: string | null; lastRestoreStatus: string | null }
export interface StorageCenterUsage extends OpsCenter { attachmentCount: number; attachmentBytes: number; questionImageCount: number; questionImageBytes: number }
export interface PlatformStorageData { capturedAt: string | null; centers: StorageCenterUsage[]; volumeTotalBytes: number | null; volumeFreeBytes: number | null; backup: BackupObservation; backupMaxAgeHours?: number }
