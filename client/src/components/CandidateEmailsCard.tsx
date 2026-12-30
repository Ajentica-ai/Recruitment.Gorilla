import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ChevronDown, Mail, Send } from 'lucide-react';
import {
  getCandidateEmailDraft,
  getCandidateEmailOptions,
  getCandidateEmails,
  resendCandidateEmail,
  sendCandidateEmail,
} from '../services/api';
import type { CandidateEmail, OutboundEmailStatus } from '../types';
import { useToast } from './ToastStack';
import SectionCard from './common/SectionCard';
import EmptyState from './common/EmptyState';
import { SkeletonRows } from './common/Loading';
import { serverErrorMessage } from '@/lib/evaluationShares';
import { Badge, type BadgeVariant } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Field, FieldStack } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { NativeSelect } from '@/components/ui/native-select';
import { Textarea } from '@/components/ui/textarea';
import { Sheet, SheetBody, SheetContent, SheetFooter, SheetHeader, SheetTitle } from '@/components/ui/sheet';
import { queryKeys } from '@/queryKeys';

const STATUS: Record<OutboundEmailStatus, { label: string; variant: BadgeVariant }> = {
  Pending: { label: 'Waiting to send', variant: 'info' },
  Sending: { label: 'Sending', variant: 'info' },
  Sent: { label: 'Sent', variant: 'success' },
  Failed: { label: 'Not delivered', variant: 'danger' },
  Unknown: { label: 'Delivery unknown', variant: 'warning' },
};

const when = (iso: string) => new Date(iso).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' });

/** Every email this candidate was sent, newest first, and the place to write a new one (#15). */
export default function CandidateEmailsCard({ candidateId, email }: { candidateId: number; email: string }) {
  const [composing, setComposing] = useState(false);
  const { data = [], isLoading, isError, refetch } = useQuery({
    queryKey: queryKeys.candidates.emails(candidateId),
    queryFn: () => getCandidateEmails(candidateId),
    // A queued email goes out within seconds, so look again while one is on its way.
    refetchInterval: (q) =>
      q.state.data?.some((e) => e.status === 'Pending' || e.status === 'Sending') ? 10_000 : false,
  });

  return (
    <SectionCard
      title="Emails"
      description={`Messages sent to ${email}. Replies go to the sender's mailbox, not here.`}
      actions={
        <Button write size="sm" variant="outline" onClick={() => setComposing(true)}>
          <Mail size={14} aria-hidden="true" />
          Write email
        </Button>
      }
    >
      {isLoading ? (
        <SkeletonRows rows={2} label="Loading emails" />
      ) : isError ? (
        <EmptyState
          variant="error"
          title="Couldn't load the emails"
          action={<Button size="sm" variant="outline" onClick={() => void refetch()}>Try again</Button>}
        />
      ) : data.length === 0 ? (
        <p className="text-muted-foreground">This candidate has not been emailed yet.</p>
      ) : (
        <ul className="flex flex-col divide-y divide-border">
          {data.map((e) => (
            <EmailRow key={e.id} candidateId={candidateId} email={e} />
          ))}
        </ul>
      )}

      {composing && <ComposeEmail candidateId={candidateId} email={email} onClose={() => setComposing(false)} />}
    </SectionCard>
  );
}

function EmailRow({ candidateId, email }: { candidateId: number; email: CandidateEmail }) {
  const [open, setOpen] = useState(false);
  const { addToast } = useToast();
  const queryClient = useQueryClient();
  const status = STATUS[email.status];

  const resend = useMutation({
    mutationFn: () => resendCandidateEmail(candidateId, email.id),
    onSuccess: (log) => {
      queryClient.setQueryData(queryKeys.candidates.emails(candidateId), log);
      addToast('Email queued again.');
    },
    onError: (err) => addToast(serverErrorMessage(err, 'Could not send that email again.'), 'danger'),
  });

  return (
    <li className="flex flex-col gap-2 py-3 first:pt-0 last:pb-0">
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
        <button
          type="button"
          aria-expanded={open}
          onClick={() => setOpen((o) => !o)}
          className="flex min-w-0 flex-1 basis-60 items-center gap-2 text-left font-medium outline-none focus-visible:ring-[3px] focus-visible:ring-[var(--focus-ring)]"
        >
          <ChevronDown size={14} aria-hidden="true" className={open ? 'shrink-0' : 'shrink-0 -rotate-90'} />
          <span className="truncate">{email.subject}</span>
        </button>
        <Badge variant={status.variant}>{status.label}</Badge>
        {email.canResend && (
          <Button write size="sm" variant="ghost" disabled={resend.isPending} onClick={() => resend.mutate()}>
            Send again
          </Button>
        )}
      </div>
      <p className="pl-[22px] text-[length:var(--text-sm)] text-muted-foreground">
        {email.templateName ?? 'One-off message'} · {when(email.sentAt ?? email.createdAt)} · by {email.sentByName}
      </p>
      {open && (
        <div className="ml-[22px] whitespace-pre-wrap break-words rounded-[var(--radius-lg)] border border-border bg-surface-muted p-4">
          <p className="mb-2 text-[length:var(--text-sm)] text-muted-foreground">To: {email.toEmail}</p>
          {email.body}
        </div>
      )}
    </li>
  );
}

// A cancellation is sent by cancelling the interview, never written by hand.
const NOT_WRITTEN_BY_HAND = 'InterviewCancelled';

function ComposeEmail({ candidateId, email, onClose }: { candidateId: number; email: string; onClose: () => void }) {
  const { addToast } = useToast();
  const queryClient = useQueryClient();
  const [template, setTemplate] = useState('');
  const [subject, setSubject] = useState('');
  const [body, setBody] = useState('');
  const [error, setError] = useState('');

  const { data: options = [] } = useQuery({ queryKey: queryKeys.candidates.emailOptions, queryFn: getCandidateEmailOptions });

  const draft = useMutation({
    mutationFn: (key: string) => getCandidateEmailDraft(candidateId, key),
    onSuccess: (d) => {
      setSubject(d.subject);
      setBody(d.body);
    },
    onError: (err) => {
      setTemplate('');
      setError(serverErrorMessage(err, 'Could not load that template.'));
    },
  });

  const send = useMutation({
    mutationFn: () => sendCandidateEmail(candidateId, { templateKey: template || null, subject: subject.trim(), body: body.trim() }),
    onSuccess: (log) => {
      queryClient.setQueryData(queryKeys.candidates.emails(candidateId), log);
      addToast('Email queued.');
      onClose();
    },
    onError: (err) => setError(serverErrorMessage(err, 'Could not send the email.')),
  });

  const pickTemplate = (key: string) => {
    setTemplate(key);
    setError('');
    if (key) draft.mutate(key);
  };

  return (
    <Sheet open onOpenChange={(o) => !o && onClose()}>
      <SheetContent className="sm:w-[min(42rem,100vw)]">
        <form
          className="contents"
          onSubmit={(e) => {
            e.preventDefault();
            setError('');
            send.mutate();
          }}
        >
          <SheetHeader>
            <SheetTitle>Email to {email}</SheetTitle>
          </SheetHeader>
          <SheetBody>
            <FieldStack>
              <Field label="Start from" help="Picking a template replaces the subject and message below.">
                {(p) => (
                  <NativeSelect {...p} value={template} onChange={(e) => pickTemplate(e.target.value)}>
                    <option value="">Blank message</option>
                    {options.filter((o) => o.key !== NOT_WRITTEN_BY_HAND).map((o) => (
                      <option key={o.key} value={o.key}>{o.name}</option>
                    ))}
                  </NativeSelect>
                )}
              </Field>
              <Field label="Subject" required>
                {(p) => <Input {...p} maxLength={200} value={subject} onChange={(e) => setSubject(e.target.value)} />}
              </Field>
              <Field
                label="Message"
                required
                help={template === 'InterviewInvitation' ? 'The calendar invite for the next interview is attached.' : undefined}
              >
                {(p) => <Textarea {...p} rows={14} maxLength={10_000} value={body} onChange={(e) => setBody(e.target.value)} />}
              </Field>
              {error && <p role="alert" className="text-[length:var(--text-sm)] text-[var(--danger-text)]">{error}</p>}
            </FieldStack>
          </SheetBody>
          <SheetFooter>
            <Button type="button" variant="outline" onClick={onClose}>Cancel</Button>
            <Button write type="submit" disabled={send.isPending || draft.isPending || !subject.trim() || !body.trim()}>
              <Send size={14} aria-hidden="true" />
              {send.isPending ? 'Sending…' : 'Send email'}
            </Button>
          </SheetFooter>
        </form>
      </SheetContent>
    </Sheet>
  );
}
