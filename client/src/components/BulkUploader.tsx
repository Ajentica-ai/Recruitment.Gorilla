import { useCallback, useEffect, useRef, useState, useMemo } from 'react';
import { useDropzone } from 'react-dropzone';
import { useQuery } from '@tanstack/react-query';
import { CheckCircle2, Copy, FileText, UploadCloud, XCircle } from 'lucide-react';
import { getActiveRoleOptions, uploadCV } from '../services/api';
import { readScanText } from '../lib/cvOcr/scanText';
import { startCVUploadHub, type CVUploadProgressEvent } from '../services/signalr';
import { onSessionEnd } from '../services/session';
import { offerableJobOpenings } from '../utils/jobOpenings';
import NoJobOpeningNotice from './common/NoJobOpeningNotice';
import UnsavedChangesGuard from './common/UnsavedChangesGuard';
import type { CVDraft } from '../types';
import { serverErrorMessage } from '@/lib/evaluationShares';
import { useReadOnly } from '@/maintenance/readOnly';
import { Alert } from '@/components/ui/alert';
import { Spinner } from '@/components/ui/spinner';
import { Progress } from '@/components/ui/progress';
import { Badge } from '@/components/ui/badge';
import { Input } from '@/components/ui/input';
import { NativeSelect } from '@/components/ui/native-select';
import { queryKeys } from '@/queryKeys';

interface Props {
  onDraftsParsed: (drafts: CVDraft[], batchId?: string) => void;
}

interface FileProgressState {
  fileName: string;
  status: 'queued' | 'ocr' | 'parsing' | 'completed' | 'error' | 'duplicate';
  error?: string | null;
}

const ACCEPTED = {
  'application/pdf': ['.pdf'],
  'application/vnd.openxmlformats-officedocument.wordprocessingml.document': ['.docx'],
};

export default function BulkUploader({ onDraftsParsed }: Props) {
  const readOnly = useReadOnly();
  const [batchName, setBatchName] = useState('');
  const [selectedRoleId, setSelectedRoleId] = useState<number | null>(null);
  const [busy, setBusy] = useState(false);
  const [done, setDone] = useState(0);
  const [total, setTotal] = useState(0);
  const [errors, setErrors] = useState<string[]>([]);
  const [duplicates, setDuplicates] = useState<string[]>([]);
  const [fileProgresses, setFileProgresses] = useState<FileProgressState[]>([]);
  const currentBatchId = useRef<string | null>(null);

  const {
    data: allRoles = [],
    isSuccess: rolesLoaded,
    isError: rolesFailed,
    refetch: refetchRoles,
  } = useQuery({
    queryKey: queryKeys.options.roles,
    queryFn: getActiveRoleOptions,
  });
  // A job opening must be selected to upload; only ones still open are offerable.
  const roles = useMemo(() => offerableJobOpenings(allRoles), [allRoles]);
  // With none to choose, the dropzone can never be satisfied, so say why instead of sitting inert.
  // Only once the query has settled: an empty list while it is still in flight is not
  // evidence of anything, and announcing it would flash the notice on every page load.
  const hasNoOpenings = rolesLoaded && roles.length === 0;
  // Assigned to something, just nothing still open: a different situation with a different fix.
  const reason = allRoles.length > 0 ? 'expired' : 'unassigned';
  // Never while a batch is in flight: the progress panel lives in this same slot, and a refetch
  // mid-upload would otherwise replace "Parsing CVs in background…" with the notice.
  const showNotice = !busy && (rolesFailed || hasNoOpenings);

  useEffect(() => {
    let active = true;
    let stopListening: (() => void) | undefined;

    // The server sends this user every upload of theirs, so another tab's batch arrives here too.
    const handleProgress = (event: CVUploadProgressEvent) => {
      // The upload's own response decides the final state; a duplicate arrives here as a generic error.
      if (event.batchId === currentBatchId.current && event.status !== 'error') {
        setFileProgresses((prev) => {
          const next = [...prev];
          if (next[event.fileIndex]) {
            next[event.fileIndex] = {
              fileName: event.fileName,
              status: event.status,
              error: event.error,
            };
          }
          return next;
        });
      }
    };

    void startCVUploadHub().then((hub) => {
      if (!active || !hub) return;
      hub.on('OnUploadProgress', handleProgress);
      stopListening = () => hub.off('OnUploadProgress', handleProgress);
    });

    return () => {
      active = false;
      stopListening?.();
    };
  }, []);

  const onDrop = useCallback(
    async (files: File[]) => {
      if (files.length === 0 || selectedRoleId == null) return;
      const batchId = `batch_${Date.now()}_${Math.random().toString(36).slice(2, 8)}`;
      currentBatchId.current = batchId;

      setBusy(true);
      setErrors([]);
      setDuplicates([]);
      setDone(0);
      setTotal(files.length);
      setFileProgresses(
        files.map((f) => ({
          fileName: f.name,
          status: 'queued',
        }))
      );

      const drafts: CVDraft[] = [];
      const failures: string[] = [];
      const skipped: string[] = [];

      const setStatus = (i: number, status: FileProgressState['status']) =>
        setFileProgresses((prev) => {
          const next = [...prev];
          if (next[i]) next[i] = { fileName: files[i].name, status };
          return next;
        });
      // A scanned PDF has no text for the server to read, so it is read here first. readScanText never rejects:
      // any failure gives null and the file uploads with no OCR text.
      const scanText = (i: number) => readScanText(files[i], { onOcrStart: () => setStatus(i, 'ocr') });

      // The next file's scan check (and OCR, for a scan) runs while the current file uploads.
      let nextScan: Promise<string | null> | null = files.length > 0 ? scanText(0) : null;
      // Leaving the page does not stop this loop, so the end of the session has to: the rest is not the next person's.
      let sessionOver = false;
      const forget = onSessionEnd(() => { sessionOver = true; });
      for (let i = 0; i < files.length; i++) {
        const file = files[i];
        const scan = nextScan!;
        nextScan = i + 1 < files.length ? scanText(i + 1) : null;

        try {
          const ocrText = await scan;
          if (sessionOver) break;
          setStatus(i, 'parsing');
          const draft = await uploadCV(
            file,
            batchId,
            i,
            files.length,
            batchName.trim() || undefined,
            selectedRoleId ?? undefined,
            ocrText ?? undefined
          );
          drafts.push(draft);
          setStatus(i, 'completed');
        } catch (err: any) {
          // 409 = the server already holds a CV with identical content.
          const isDuplicate = err?.response?.status === 409;
          (isDuplicate ? skipped : failures).push(file.name);
          setFileProgresses((prev) => {
            const next = [...prev];
            if (next[i])
              next[i] = {
                fileName: file.name,
                status: isDuplicate ? 'duplicate' : 'error',
                error: serverErrorMessage(err, 'Failed to extract file'),
              };
            return next;
          });
        } finally {
          setDone((d) => d + 1);
        }
      }

      forget();
      if (sessionOver) return;

      setErrors(failures);
      setDuplicates(skipped);
      setBusy(false);
      if (drafts.length > 0) onDraftsParsed(drafts, batchId);
    },
    [batchName, selectedRoleId, onDraftsParsed]
  );

  const { getRootProps, getInputProps, isDragActive } = useDropzone({
    onDrop,
    accept: ACCEPTED,
    disabled: readOnly || busy || selectedRoleId == null || hasNoOpenings || rolesFailed,
  });

  const className = [
    'empty-state',
    'dropzone',
    isDragActive && 'dropzone--active',
    busy && 'dropzone--busy',
    (selectedRoleId == null || readOnly) && !busy && 'dropzone--disabled',
  ]
    .filter(Boolean)
    .join(' ');

  const left = total - done;

  return (
    <div className="page-stack page-stack--tight">
      <UnsavedChangesGuard
        when={busy}
        title="Leave while CVs are uploading?"
        message={`${left} file${left === 1 ? '' : 's'} still uploading. If you leave, you will not see which ones could not be read.`}
      />
      <div className="flex flex-wrap items-center gap-4 mb-1">
        <div className="flex items-center gap-2" style={{ maxWidth: 360, width: '100%' }}>
          <label htmlFor="batch-name-input" className="text-[length:var(--text-sm)] font-semibold text-muted-foreground whitespace-nowrap">
            Batch Label:
          </label>
          <Input
            id="batch-name-input"
            className="h-[var(--control-h-sm)] text-[length:var(--text-sm)]"
            placeholder="e.g. Q3 Senior Engineering Intake"
            maxLength={200}
            value={batchName}
            disabled={busy}
            onChange={(e) => setBatchName(e.target.value)}
          />
        </div>

        <div className="flex items-center gap-2" style={{ maxWidth: 360, width: '100%' }}>
          <label htmlFor="job-role-select" className="text-[length:var(--text-sm)] font-semibold text-muted-foreground whitespace-nowrap">
            Job Opening:
          </label>
          <NativeSelect
            id="job-role-select"
            size="sm"
            required
            value={selectedRoleId ?? ''}
            disabled={busy}
            onChange={(e) => setSelectedRoleId(e.target.value ? Number(e.target.value) : null)}
            aria-label="Target Job Opening"
          >
            <option value="">Select Job Opening…</option>
            {roles.map((r) => (
              <option key={r.id} value={r.id}>
                {r.name}
              </option>
            ))}
          </NativeSelect>
        </div>
      </div>

      {showNotice ? (
        <NoJobOpeningNotice
          reason={reason}
          failed={rolesFailed}
          onRetry={() => void refetchRoles()}
        />
      ) : (
      <div {...getRootProps()} className={className}>
        <input {...getInputProps()} />
        {busy ? (
          <div className="dropzone__progress" role="status" aria-live="polite">
            <Spinner aria-hidden="true" />
            <div className="empty-state-title">Parsing CVs in background…</div>
            <div className="empty-state-description">
              {done} of {total} read
            </div>
            <Progress
              className="dropzone__bar"
              value={total ? (done / total) * 100 : 0}
              aria-label={`Parsed ${done} of ${total} files`}
            />
          </div>
        ) : selectedRoleId == null ? (
          <>
            <span className="empty-state__icon">
              <UploadCloud size={20} strokeWidth={1.75} aria-hidden="true" />
            </span>
            <div className="empty-state-title">Choose a job opening first</div>
            <div className="empty-state-description">
              Select the job opening these CVs are for, then drag &amp; drop or click to browse.
            </div>
          </>
        ) : (
          <>
            <span className="empty-state__icon">
              <UploadCloud size={20} strokeWidth={1.75} aria-hidden="true" />
            </span>
            <div className="empty-state-title">Drag &amp; drop CVs here, or click to browse</div>
            <div className="empty-state-description">
              PDF or Word (.docx), up to 10&nbsp;MB each. Several at once is fine — real-time
              processing will parse them in the background.
            </div>
          </>
        )}
      </div>
      )}

      {busy && fileProgresses.length > 0 && (
        <div className="card p-4 shadow-xs border border-border">
          <div className="text-[length:var(--text-sm)] font-bold text-muted-foreground uppercase mb-2">Live Parsing Queue</div>
          <div className="flex flex-col gap-2">
            {fileProgresses.map((fp, i) => (
              <div
                key={i}
                className="flex items-center justify-between p-2 rounded-[var(--radius-md)] bg-muted border border-border text-[length:var(--text-sm)]"
              >
                <div className="flex items-center gap-2 truncate mr-2">
                  <FileText size={14} className="text-muted-foreground shrink-0" />
                  <span className="font-semibold truncate">{fp.fileName}</span>
                </div>
                <div className="shrink-0">
                  {fp.status === 'queued' && (
                    <Badge variant="neutral">Queued</Badge>
                  )}
                  {fp.status === 'ocr' && (
                    <Badge variant="brand">
                      <Spinner className="size-3" />
                      Reading scan (OCR)
                    </Badge>
                  )}
                  {fp.status === 'parsing' && (
                    <Badge variant="brand">
                      <Spinner className="size-3" />
                      Parsing
                    </Badge>
                  )}
                  {fp.status === 'completed' && (
                    <Badge variant="success">
                      <CheckCircle2 />
                      Extracted
                    </Badge>
                  )}
                  {fp.status === 'duplicate' && (
                    <Badge variant="warning" title={fp.error ?? undefined}>
                      <Copy />
                      Duplicate
                    </Badge>
                  )}
                  {fp.status === 'error' && (
                    <Badge variant="danger">
                      <XCircle />
                      Failed
                    </Badge>
                  )}
                </div>
              </div>
            ))}
          </div>
        </div>
      )}

      {duplicates.length > 0 && (
        <Alert variant="warning" className="mb-0">
          Skipped {duplicates.length} duplicate CV{duplicates.length === 1 ? '' : 's'} that{' '}
          {duplicates.length === 1 ? 'has' : 'have'} already been uploaded: {duplicates.join(', ')}
        </Alert>
      )}

      {errors.length > 0 && (
        <Alert variant="warning" className="mb-0">
          Could not parse {errors.length} file{errors.length === 1 ? '' : 's'}: {errors.join(', ')}
        </Alert>
      )}
    </div>
  );
}
