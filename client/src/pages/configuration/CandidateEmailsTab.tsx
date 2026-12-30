import { useRef, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { TriangleAlert } from 'lucide-react';
import { getCandidateEmailTemplates, saveCandidateEmailTemplate } from '../../services/api';
import type { CandidateEmailTemplate } from '../../types';
import { useToast } from '../../components/ToastStack';
import SectionCard from '../../components/common/SectionCard';
import EmptyState from '../../components/common/EmptyState';
import { SkeletonRows } from '../../components/common/Loading';
import { serverErrorMessage } from '@/lib/evaluationShares';
import { fillTags } from '@/lib/mergeTags';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { CheckboxField, Field, FieldStack } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { NativeSelect } from '@/components/ui/native-select';
import { Textarea } from '@/components/ui/textarea';
import { queryKeys } from '@/queryKeys';

const QUERY_KEY = queryKeys.config.candidateEmails;
const CANCELLATION = 'InterviewCancelled';

/** The wording of the emails candidates receive, and which of them are on (#15). */
export default function CandidateEmailsTab() {
  const [selected, setSelected] = useState('');
  const { data, isLoading, isError, refetch } = useQuery({ queryKey: QUERY_KEY, queryFn: getCandidateEmailTemplates });

  if (isLoading) return <SkeletonRows rows={6} label="Loading candidate emails" />;
  if (isError || !data)
    return (
      <EmptyState
        variant="error"
        title="Couldn't load the candidate emails"
        action={<Button variant="outline" onClick={() => void refetch()}>Try again</Button>}
      />
    );

  const template = data.templates.find((t) => t.key === selected) ?? data.templates[0];

  return (
    <div className="flex flex-col gap-4">
      {data.deliveryWarning && (
        <Alert variant="warning">
          <TriangleAlert className="size-4" aria-hidden="true" />
          <AlertDescription>{data.deliveryWarning}</AlertDescription>
        </Alert>
      )}
      <Field label="Email" className="max-w-md">
        {(p) => (
          <NativeSelect {...p} value={template.key} onChange={(e) => setSelected(e.target.value)}>
            {data.templates.map((t) => (
              <option key={t.key} value={t.key}>{t.name} ({t.key === CANCELLATION ? 'always sent' : t.enabled ? 'on' : 'off'})</option>
            ))}
          </NativeSelect>
        )}
      </Field>
      {/* Keyed, so picking another email starts from its own saved text. */}
      <TemplateEditor key={template.key} template={template} />
    </div>
  );
}

function TemplateEditor({ template }: { template: CandidateEmailTemplate }) {
  const { addToast } = useToast();
  const queryClient = useQueryClient();
  const [subject, setSubject] = useState(template.subject);
  const [body, setBody] = useState(template.body);
  const [enabled, setEnabled] = useState(template.enabled);
  const [error, setError] = useState('');
  const bodyRef = useRef<HTMLTextAreaElement>(null);

  const save = useMutation({
    mutationFn: () => saveCandidateEmailTemplate(template.key, { subject, body, enabled }),
    onSuccess: (fresh) => {
      queryClient.setQueryData(QUERY_KEY, fresh);
      void queryClient.invalidateQueries({ queryKey: queryKeys.candidates.emailOptions });
      addToast(`${template.name} saved.`);
    },
    onError: (err) => setError(serverErrorMessage(err, 'Could not save the email.')),
  });

  const insertTag = (tag: string) => {
    const field = bodyRef.current;
    const at = field?.selectionStart ?? body.length;
    const end = field?.selectionEnd ?? at;
    setBody(`${body.slice(0, at)}{{${tag}}}${body.slice(end)}`);
    field?.focus();
  };

  const isApplicationReceived = template.key === 'ApplicationReceived';
  const isCancellation = template.key === CANCELLATION;

  return (
    <div className="grid grid-cols-1 items-start gap-6 lg:grid-cols-2">
      <SectionCard title={template.name} description={template.when}>
        <form
          onSubmit={(e) => {
            e.preventDefault();
            setError('');
            save.mutate();
          }}
        >
          <FieldStack>
            {isCancellation ? (
              <p className="text-[length:var(--text-sm)] text-muted-foreground">
                Always sent to a candidate who was emailed an invitation, so nobody turns up to a cancelled interview.
              </p>
            ) : (
              <CheckboxField
                id="candidate-email-enabled"
                label={isApplicationReceived ? 'Send this automatically' : 'Tick "Email the candidate" by default'}
                description={
                  isApplicationReceived
                    ? 'Every new candidate gets it, bulk approvals included.'
                    : 'Recruiters can still tick or untick it each time.'
                }
                checked={enabled}
                onCheckedChange={(c) => setEnabled(c === true)}
              />
            )}
            <Field label="Subject" required>
              {(p) => <Input {...p} maxLength={200} value={subject} onChange={(e) => setSubject(e.target.value)} />}
            </Field>
            <Field label="Message" required>
              {(p) => (
                <Textarea {...p} ref={bodyRef} rows={14} maxLength={10_000} value={body} onChange={(e) => setBody(e.target.value)} />
              )}
            </Field>
            <div className="flex flex-wrap items-center gap-2" role="group" aria-label="Insert a detail">
              <span className="text-[length:var(--text-sm)] text-muted-foreground">Insert:</span>
              {template.tags.map((t) => (
                <Button key={t} type="button" size="sm" variant="outline" onClick={() => insertTag(t)}>
                  {t.replaceAll('_', ' ')}
                </Button>
              ))}
            </div>
            {error && <p role="alert" className="text-[length:var(--text-sm)] text-[var(--danger-text)]">{error}</p>}
            <div>
              <Button write type="submit" disabled={save.isPending || !subject.trim() || !body.trim()}>
                {save.isPending ? 'Saving…' : 'Save email'}
              </Button>
            </div>
          </FieldStack>
        </form>
      </SectionCard>

      <SectionCard title="Preview" description="With example details." actions={<Badge variant="neutral">Example</Badge>}>
        <p className="mb-3 font-semibold" data-testid="preview-subject">{fillTags(subject)}</p>
        <div className="whitespace-pre-wrap break-words" data-testid="preview-body">{fillTags(body)}</div>
      </SectionCard>
    </div>
  );
}
