import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { ArrowDown, ArrowUp, Plus, Trash2, X } from 'lucide-react';
import { createEvaluationRubric, updateEvaluationRubric } from '../../services/api';
import type { EvaluationRubric, UpsertEvaluationRubricPayload } from '../../types';
import { balanceTo100, totalWeight, weightsAreBalanced } from '../../utils/rubricWeights';
import { serverErrorMessage } from '@/lib/evaluationShares';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { CheckboxField, Field } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { NativeSelect } from '@/components/ui/native-select';
import { Textarea } from '@/components/ui/textarea';
import { Sheet, SheetBody, SheetContent, SheetFooter, SheetHeader, SheetTitle } from '@/components/ui/sheet';
import { queryKeys } from '@/queryKeys';

interface CriterionDraft {
  uid: string;
  id: number | null;
  key: string;
  label: string;
  hint: string;
}

/** Numbers are kept as typed, so a half-typed "2." is not rewritten under the cursor. */
interface DomainDraft {
  uid: string;
  id: number | null;
  name: string;
  weight: string;
  hasGate: boolean;
  gateMin: string;
  gateLabel: string;
  criteria: CriterionDraft[];
}

let nextUid = 0;
const uid = () => `r${nextUid++}`;
const num = (s: string) => (s.trim() === '' ? NaN : Number(s));
const weightOf = (d: DomainDraft) => num(d.weight) || 0;

const newCriterion = (label = '', hint = ''): CriterionDraft => ({ uid: uid(), id: null, key: '', label, hint });
const newDomain = (name: string, weight: number, criteria: CriterionDraft[]): DomainDraft => ({
  uid: uid(), id: null, name, weight: String(weight), hasGate: false, gateMin: '3', gateLabel: '', criteria,
});

const starterDomains = (): DomainDraft[] => [
  newDomain('Technical Competency', 60, [
    newCriterion('Core Technical Knowledge', 'Depth of domain knowledge and practical experience'),
    newCriterion('Problem Solving & Architecture', 'Ability to dissect complexity and design robust solutions'),
  ]),
  newDomain('Soft Skills & Communication', 40, [
    newCriterion('Communication Clarity', 'Ability to articulate ideas effectively and listen attentively'),
  ]),
];

function toDrafts(rubric: EvaluationRubric): { domains: DomainDraft[]; wasSplitEvenly: boolean } {
  const byId = new Map(rubric.criteria.map((c) => [c.id, c]));
  const domains = rubric.domains.map((d): DomainDraft => ({
    uid: uid(),
    id: d.id,
    name: d.name,
    weight: String(d.weight),
    hasGate: d.gateMinAverage != null,
    gateMin: String(d.gateMinAverage ?? 3),
    gateLabel: d.gateLabel ?? '',
    criteria: d.criterionIds
      .map((id) => byId.get(id))
      .filter((c) => c !== undefined)
      .map((c) => ({ uid: uid(), id: c.id, key: c.key, label: c.label, hint: c.hint ?? '' })),
  }));
  // A rubric without weights: one the migration did not reach. Start it from an even split rather than an error.
  const wasSplitEvenly = domains.length > 0 && totalWeight(rubric.domains.map((d) => d.weight)) === 0;
  if (wasSplitEvenly) balanceTo100(domains.map(() => 0)).forEach((w, i) => (domains[i].weight = String(w)));
  return { domains: domains.length > 0 ? domains : starterDomains(), wasSplitEvenly };
}

/** A key for a new criterion: its label's letters and digits, made unique. Existing criteria keep theirs for good. */
function keyFor(label: string, used: Set<string>): string {
  const base = label.replace(/[^a-zA-Z0-9]/g, '').slice(0, 50) || 'Criterion';
  let key = base;
  for (let n = 2; used.has(key.toLowerCase()); n++) key = `${base}${n}`;
  used.add(key.toLowerCase());
  return key;
}

const move = <T,>(list: T[], from: number, by: number): T[] => {
  const next = [...list];
  const [item] = next.splice(from, 1);
  next.splice(from + by, 0, item);
  return next;
};

function MoveButtons({ what, index, count, onMove }: { what: string; index: number; count: number; onMove: (by: number) => void }) {
  return (
    <span className="flex shrink-0">
      <Button type="button" variant="ghost" size="sm" className="btn-icon" aria-label={`Move ${what} up`} disabled={index === 0} onClick={() => onMove(-1)}>
        <ArrowUp size={13} aria-hidden="true" />
      </Button>
      <Button type="button" variant="ghost" size="sm" className="btn-icon" aria-label={`Move ${what} down`} disabled={index === count - 1} onClick={() => onMove(1)}>
        <ArrowDown size={13} aria-hidden="true" />
      </Button>
    </span>
  );
}

/** Creates or edits a rubric: weighted domains, their criteria and gates (#165). */
export default function RubricEditor({
  rubric,
  makeDefault,
  onClose,
}: {
  /** Null for a new rubric. */
  rubric: EvaluationRubric | null;
  /** Whether a new rubric starts as the default (there is none yet). */
  makeDefault: boolean;
  onClose: () => void;
}) {
  const queryClient = useQueryClient();
  const [initial] = useState(() => (rubric ? toDrafts(rubric) : { domains: starterDomains(), wasSplitEvenly: false }));
  const [name, setName] = useState(rubric?.name ?? '');
  const [description, setDescription] = useState(rubric?.description ?? '');
  const [isDefault, setIsDefault] = useState(rubric?.isDefault ?? makeDefault);
  const [isActive, setIsActive] = useState(rubric?.isActive ?? true);
  const [hiringBar, setHiringBar] = useState(String(rubric?.hiringBar ?? 3));
  const [strongThreshold, setStrongThreshold] = useState(String(rubric?.strongThreshold ?? 3.75));
  const [domains, setDomains] = useState<DomainDraft[]>(initial.domains);
  const [showSplitNote, setShowSplitNote] = useState(initial.wasSplitEvenly);
  const [error, setError] = useState('');

  const total = totalWeight(domains.map(weightOf));
  const balanced = weightsAreBalanced(domains.map(weightOf));

  const setDomain = (id: string, patch: Partial<DomainDraft>) =>
    setDomains((all) => all.map((d) => (d.uid === id ? { ...d, ...patch } : d)));
  const setCriterion = (d: DomainDraft, id: string, patch: Partial<CriterionDraft>) =>
    setDomain(d.uid, { criteria: d.criteria.map((c) => (c.uid === id ? { ...c, ...patch } : c)) });

  const balance = () => {
    const weights = balanceTo100(domains.map(weightOf));
    setDomains((all) => all.map((d, i) => ({ ...d, weight: String(weights[i]) })));
  };

  /** The payload, or why it cannot be saved. The server checks all of this again. */
  const build = (): UpsertEvaluationRubricPayload | string => {
    if (!name.trim()) return 'A rubric name is required.';
    const bar = num(hiringBar);
    const strong = num(strongThreshold);
    if (![bar, strong].every((n) => n >= 1 && n <= 5)) return 'The hiring bar and the strong threshold must be between 1 and 5.';
    if (strong < bar) return 'The strong threshold cannot be below the hiring bar.';
    for (const d of domains) {
      if (!d.name.trim()) return 'All domains must have a name.';
      if (!(num(d.weight) >= 0)) return `Enter a weight for "${d.name.trim()}".`;
      if (d.hasGate && !(num(d.gateMin) >= 1 && num(d.gateMin) <= 5)) return `The gate of "${d.name.trim()}" must be between 1 and 5.`;
      if (d.criteria.length === 0) return `"${d.name.trim()}" must have at least one criterion.`;
      if (d.criteria.some((c) => !c.label.trim())) return 'All criteria must have a label.';
    }
    if (!balanced) return `Domain weights must total 100. They total ${total}.`;

    const used = new Set(domains.flatMap((d) => d.criteria).filter((c) => c.key).map((c) => c.key.toLowerCase()));
    return {
      name: name.trim(),
      description: description.trim() || null,
      isDefault,
      isActive,
      hiringBar: bar,
      strongThreshold: strong,
      domains: domains.map((d) => ({
        id: d.id,
        name: d.name.trim(),
        weight: num(d.weight),
        gateMinAverage: d.hasGate ? num(d.gateMin) : null,
        gateLabel: d.hasGate ? d.gateLabel.trim() || null : null,
        criteria: d.criteria.map((c) => ({
          id: c.id,
          key: c.key || keyFor(c.label, used),
          label: c.label.trim(),
          hint: c.hint.trim() || null,
        })),
      })),
    };
  };

  const save = useMutation({
    mutationFn: (payload: UpsertEvaluationRubricPayload) =>
      rubric ? updateEvaluationRubric(rubric.id, payload) : createEvaluationRubric(payload),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.evaluations.rubrics });
      // Both show the name of an opening's rubric.
      void queryClient.invalidateQueries({ queryKey: queryKeys.jobs });
      void queryClient.invalidateQueries({ queryKey: queryKeys.config.jobOpenings });
      void queryClient.invalidateQueries({ queryKey: queryKeys.interviews.rubrics });
      onClose();
    },
    onError: (err) => setError(serverErrorMessage(err, 'Could not save the rubric.')),
  });

  const submit = (e: React.FormEvent) => {
    e.preventDefault();
    const payload = build();
    if (typeof payload === 'string') setError(payload);
    else {
      setError('');
      save.mutate(payload);
    }
  };

  return (
    <Sheet open onOpenChange={(open) => !open && onClose()}>
      <SheetContent className="sm:w-[min(52rem,100vw)]">
        <form onSubmit={submit} className="contents" noValidate>
          <SheetHeader>
            <SheetTitle>{rubric ? `Edit rubric: ${rubric.name}` : 'New evaluation rubric'}</SheetTitle>
          </SheetHeader>

          <SheetBody>
            {showSplitNote && (
              <Alert variant="info" className="mb-4">
                <AlertDescription className="flex flex-wrap items-center justify-between gap-2">
                  This rubric had no weights, so each domain starts with an even share. Adjust them and save.
                  <Button type="button" size="sm" variant="ghost" onClick={() => setShowSplitNote(false)}>Dismiss</Button>
                </AlertDescription>
              </Alert>
            )}

            <div className="mb-6 grid grid-cols-12 gap-4">
              <Field label="Rubric name" required className="col-span-12 md:col-span-8">
                {(p) => <Input {...p} autoFocus maxLength={200} placeholder="e.g. Senior Backend Engineer" value={name} onChange={(e) => setName(e.target.value)} />}
              </Field>
              <div className="col-span-12 flex flex-col justify-end gap-2 md:col-span-4">
                <CheckboxField id="rubric-is-default" label="Default rubric" checked={isDefault} onCheckedChange={setIsDefault} />
                <CheckboxField id="rubric-is-active" label="Active" checked={isActive} onCheckedChange={setIsActive} />
              </div>
              <Field label="Description" className="col-span-12">
                {(p) => <Textarea {...p} rows={2} maxLength={1000} placeholder="The level, department or scope this rubric is for" value={description} onChange={(e) => setDescription(e.target.value)} />}
              </Field>
              <Field label="Hiring bar" help="A domain average below this is Below bar." className="col-span-6">
                {(p) => <Input {...p} type="number" step="0.05" min="1" max="5" value={hiringBar} onChange={(e) => setHiringBar(e.target.value)} />}
              </Field>
              <Field label="Strong from" help="A domain average at or above this is Strong." className="col-span-6">
                {(p) => <Input {...p} type="number" step="0.05" min="1" max="5" value={strongThreshold} onChange={(e) => setStrongThreshold(e.target.value)} />}
              </Field>
            </div>

            <div className="mb-3 flex flex-wrap items-center justify-between gap-2 border-b border-border pb-3">
              <div className="min-w-0 basis-60 grow">
                <h4 className="font-semibold">Domains and criteria</h4>
                <p className="text-[length:var(--text-sm)] text-muted-foreground">
                  The score is each domain&apos;s average, counted by its weight. Changes never affect evaluations already submitted.
                </p>
              </div>
              <Button type="button" variant="outline" size="sm" onClick={() => setDomains((all) => [...all, newDomain('', 0, [newCriterion()])])}>
                <Plus size={13} aria-hidden="true" /> Add domain
              </Button>
            </div>

            {/* Says where the total stands without turning anything red while someone is still typing. */}
            <div className="mb-4 flex min-h-9 flex-wrap items-center gap-2" role="status">
              {balanced ? (
                <Badge variant="success">Weights total {total}</Badge>
              ) : (
                <>
                  <span className="text-[length:var(--text-sm)]">
                    Weights total {total}. {total < 100 ? `${totalWeight([100, -total])} left to allocate.` : `${totalWeight([total, -100])} over.`}
                  </span>
                  <Button type="button" size="sm" variant="outline" onClick={balance}>Balance to 100</Button>
                </>
              )}
            </div>

            <div className="flex flex-col gap-4">
              {domains.map((d, di) => {
                const label = d.name.trim() || `domain ${di + 1}`;
                return (
                  <fieldset key={d.uid} className="min-w-0 rounded-[var(--radius-lg)] border border-border bg-surface-muted p-4">
                    <legend className="sr-only">{label}</legend>
                    {/* Wraps rather than squeezing, so the chip and the name both keep their content on a phone (#82). */}
                    <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
                      <div className="flex min-w-0 grow basis-60 items-center gap-2">
                        <span className="badge bg-secondary-subtle text-text-soft shrink-0 whitespace-nowrap">Domain {di + 1}</span>
                        <Input
                          className="h-[var(--control-h-sm)] min-w-0 text-[length:var(--text-sm)] font-semibold"
                          aria-label={`Name of domain ${di + 1}`}
                          placeholder="Domain name (e.g. Technical knowledge)"
                          maxLength={150}
                          value={d.name}
                          onChange={(e) => setDomain(d.uid, { name: e.target.value })}
                        />
                      </div>
                      <div className="flex shrink-0 items-center gap-1.5">
                        <label className="flex items-center gap-1.5 text-[length:var(--text-sm)] text-muted-foreground">
                          Weight
                          <Input
                            className="h-[var(--control-h-sm)] w-20 text-[length:var(--text-sm)]"
                            type="number"
                            step="0.1"
                            min="0"
                            max="100"
                            aria-label={`Weight of ${label}`}
                            value={d.weight}
                            onChange={(e) => setDomain(d.uid, { weight: e.target.value })}
                          />
                        </label>
                        <MoveButtons what={label} index={di} count={domains.length} onMove={(by) => setDomains((all) => move(all, di, by))} />
                        {domains.length > 1 && (
                          <Button
                            type="button"
                            variant="ghost"
                            size="sm"
                            className="btn-icon text-[var(--danger-text)]"
                            aria-label={`Remove ${label}`}
                            onClick={() => setDomains((all) => all.filter((x) => x.uid !== d.uid))}
                          >
                            <Trash2 size={13} aria-hidden="true" />
                          </Button>
                        )}
                      </div>
                    </div>

                    <div className="flex flex-col gap-2">
                      {d.criteria.map((c, ci) => {
                        const what = c.label.trim() || `criterion ${ci + 1}`;
                        return (
                          <div key={c.uid} className="flex items-center gap-2 rounded-[var(--radius-md)] border border-border bg-background p-2">
                            <div className="grid grow grid-cols-12 gap-2">
                              <Input
                                className="col-span-12 h-[var(--control-h-sm)] text-[length:var(--text-sm)] md:col-span-5"
                                aria-label={`Label of criterion ${ci + 1} in ${label}`}
                                placeholder="Criterion (e.g. System design)"
                                maxLength={200}
                                value={c.label}
                                onChange={(e) => setCriterion(d, c.uid, { label: e.target.value })}
                              />
                              <Input
                                className="col-span-12 h-[var(--control-h-sm)] text-[length:var(--text-sm)] md:col-span-7"
                                aria-label={`Hint for ${what}`}
                                placeholder="Evaluation guide hint: what to look for"
                                maxLength={500}
                                value={c.hint}
                                onChange={(e) => setCriterion(d, c.uid, { hint: e.target.value })}
                              />
                            </div>
                            <MoveButtons what={what} index={ci} count={d.criteria.length} onMove={(by) => setDomain(d.uid, { criteria: move(d.criteria, ci, by) })} />
                            {d.criteria.length > 1 && (
                              <Button
                                type="button"
                                variant="ghost"
                                size="sm"
                                className="btn-icon shrink-0 text-muted-foreground"
                                aria-label={`Remove ${what}`}
                                onClick={() => setDomain(d.uid, { criteria: d.criteria.filter((x) => x.uid !== c.uid) })}
                              >
                                <X size={13} aria-hidden="true" />
                              </Button>
                            )}
                          </div>
                        );
                      })}
                    </div>

                    <div className="mt-3 flex flex-wrap items-end gap-2">
                      <Button type="button" variant="outline" size="sm" onClick={() => setDomain(d.uid, { criteria: [...d.criteria, newCriterion()] })}>
                        <Plus size={12} aria-hidden="true" /> Add criterion
                      </Button>
                      <NativeSelect
                        className="w-auto"
                        aria-label={`Gate for ${label}`}
                        value={d.hasGate ? 'gate' : 'none'}
                        onChange={(e) => setDomain(d.uid, { hasGate: e.target.value === 'gate' })}
                      >
                        <option value="none">No gate</option>
                        <option value="gate">Must average at least</option>
                      </NativeSelect>
                      {d.hasGate && (
                        <>
                          <Input
                            className="w-20"
                            type="number"
                            step="0.1"
                            min="1"
                            max="5"
                            aria-label={`Lowest average for ${label}`}
                            value={d.gateMin}
                            onChange={(e) => setDomain(d.uid, { gateMin: e.target.value })}
                          />
                          <Input
                            className="min-w-0 grow basis-40"
                            maxLength={100}
                            aria-label={`Name of the gate for ${label}`}
                            placeholder="Gate name (optional)"
                            value={d.gateLabel}
                            onChange={(e) => setDomain(d.uid, { gateLabel: e.target.value })}
                          />
                        </>
                      )}
                    </div>
                    {d.hasGate && (
                      <p className="mt-2 text-[length:var(--text-sm)] text-muted-foreground">
                        Below this, the result is Lean Hire at best. The score itself does not change.
                      </p>
                    )}
                  </fieldset>
                );
              })}
            </div>
          </SheetBody>

          <SheetFooter>
            {/* In the footer, not at the top: that is off screen by the time a long rubric is saved. */}
            {error && <p role="alert" className="mr-auto min-w-0 text-[length:var(--text-sm)] text-[var(--danger-text)]">{error}</p>}
            <Button type="button" variant="outline" onClick={onClose}>Cancel</Button>
            <Button write type="submit" disabled={save.isPending}>{save.isPending ? 'Saving…' : 'Save rubric'}</Button>
          </SheetFooter>
        </form>
      </SheetContent>
    </Sheet>
  );
}
