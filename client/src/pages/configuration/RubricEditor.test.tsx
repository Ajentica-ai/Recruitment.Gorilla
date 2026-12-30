import { describe, it, expect, vi, beforeEach } from 'vitest';
import { fireEvent, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { queryKeys } from '@/queryKeys';
import { watchKeys } from '../../test/staleKeys';
import { renderWithProviders } from '../../test/renderWithProviders';
import RubricEditor from './RubricEditor';
import { createEvaluationRubric, updateEvaluationRubric } from '../../services/api';
import type { EvaluationRubric } from '../../types';

vi.mock('../../services/api', () => ({ createEvaluationRubric: vi.fn(), updateEvaluationRubric: vi.fn() }));

const rubric = (weights = [60, 40]): EvaluationRubric => ({
  id: 4, name: 'Backend', description: null, isDefault: false, isActive: true, criteriaCount: 3, assignedRolesCount: 0, createdAt: '', updatedAt: '',
  hiringBar: 3, strongThreshold: 3.75, bands: [],
  criteria: [
    { id: 11, evaluationRubricId: 4, sectionName: 'Tech', key: 'Design', label: 'Design', hint: null, sortOrder: 1 },
    { id: 12, evaluationRubricId: 4, sectionName: 'Tech', key: 'Code', label: 'Coding', hint: 'Look', sortOrder: 2 },
    { id: 13, evaluationRubricId: 4, sectionName: 'People', key: 'Talk', label: 'Talk', hint: null, sortOrder: 3 },
  ],
  domains: [
    { id: 1, name: 'Tech', weight: weights[0], sortOrder: 1, gateMinAverage: 3, gateLabel: 'Must code', criterionIds: [11, 12] },
    { id: 2, name: 'People', weight: weights[1], sortOrder: 2, gateMinAverage: null, gateLabel: null, criterionIds: [13] },
  ],
});
const onClose = vi.fn();
const open = (r: EvaluationRubric | null = rubric()) => renderWithProviders(<RubricEditor rubric={r} makeDefault={false} onClose={onClose} />);
const setWeight = (name: string, value: string) => fireEvent.change(screen.getByLabelText(`Weight of ${name}`), { target: { value } });
const save = () => userEvent.click(screen.getByRole('button', { name: 'Save rubric' }));
const saved = async () => {
  await waitFor(() => expect(updateEvaluationRubric).toHaveBeenCalledTimes(1));
  return vi.mocked(updateEvaluationRubric).mock.calls[0][1];
};

describe('RubricEditor', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(updateEvaluationRubric).mockResolvedValue(rubric());
    vi.mocked(createEvaluationRubric).mockResolvedValue(rubric());
  });

  it('sends an unchanged rubric back with its ids, keys and gate', async () => {
    open();
    await save();
    expect((await saved()).domains).toEqual([
      { id: 1, name: 'Tech', weight: 60, gateMinAverage: 3, gateLabel: 'Must code', criteria: [
        { id: 11, key: 'Design', label: 'Design', hint: null }, { id: 12, key: 'Code', label: 'Coding', hint: 'Look' } ] },
      { id: 2, name: 'People', weight: 40, gateMinAverage: null, gateLabel: null, criteria: [{ id: 13, key: 'Talk', label: 'Talk', hint: null }] },
    ]);
    expect(onClose).toHaveBeenCalled();
  });

  it('shows the running total, blocks saving when it is off, and balances it', async () => {
    open();
    expect(screen.getByText('Weights total 100')).toBeInTheDocument();
    setWeight('Tech', '55');
    expect(screen.getByText(/Weights total 95\. 5 left to allocate\./)).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument(); // nothing turns red while typing
    await save();
    expect(screen.getByRole('alert')).toHaveTextContent('They total 95.');
    expect(updateEvaluationRubric).not.toHaveBeenCalled();

    await userEvent.click(screen.getByRole('button', { name: 'Balance to 100' }));
    expect(screen.getByLabelText('Weight of Tech')).toHaveValue(57.9);
    expect(screen.getByLabelText('Weight of People')).toHaveValue(42.1);
    await save();
    expect((await saved()).domains.map((d) => d.weight)).toEqual([57.9, 42.1]);
  });

  it('accepts three domains that cannot total exactly 100', async () => {
    open(null);
    await userEvent.type(screen.getByLabelText(/Rubric name/), 'Three');
    await userEvent.click(screen.getByRole('button', { name: 'Add domain' }));
    fireEvent.change(screen.getByLabelText('Name of domain 3'), { target: { value: 'Third' } });
    fireEvent.change(screen.getByLabelText('Label of criterion 1 in Third'), { target: { value: 'Core Technical Knowledge' } });
    for (const n of ['Technical Competency', 'Soft Skills & Communication', 'Third']) setWeight(n, '33.3');
    await save();
    await waitFor(() => expect(createEvaluationRubric).toHaveBeenCalled());
    const keys = vi.mocked(createEvaluationRubric).mock.calls[0][0].domains.flatMap((d) => d.criteria.map((c) => c.key));
    expect(keys).toEqual(['CoreTechnicalKnowledge', 'ProblemSolvingArchitecture', 'CommunicationClarity', 'CoreTechnicalKnowledge2']);
  });

  it('reorders domains and criteria with buttons, and keeps a key when its label changes', async () => {
    open();
    expect(screen.getByRole('button', { name: 'Move Tech up' })).toBeDisabled();
    await userEvent.click(screen.getByRole('button', { name: 'Move Coding up' }));
    await userEvent.click(screen.getByRole('button', { name: 'Move People up' }));
    fireEvent.change(screen.getByLabelText('Label of criterion 1 in Tech'), { target: { value: 'Programming' } });
    await save();
    const payload = await saved();
    expect(payload.domains.map((d) => d.name)).toEqual(['People', 'Tech']);
    expect(payload.domains[1].criteria.map((c) => [c.id, c.key, c.label])).toEqual([[12, 'Code', 'Programming'], [11, 'Design', 'Design']]);
  });

  it('adds and removes a gate', async () => {
    open();
    await userEvent.selectOptions(screen.getByLabelText('Gate for Tech'), 'none');
    await userEvent.selectOptions(screen.getByLabelText('Gate for People'), 'gate');
    fireEvent.change(screen.getByLabelText('Lowest average for People'), { target: { value: '2.5' } });
    await save();
    expect((await saved()).domains.map((d) => [d.gateMinAverage, d.gateLabel])).toEqual([[null, null], [2.5, null]]);
  });

  it('starts a rubric without weights from an even split, and says so', async () => {
    open(rubric([0, 0]));
    expect(screen.getByText(/starts with an even share/)).toBeInTheDocument();
    expect(screen.getByLabelText('Weight of Tech')).toHaveValue(50);
    await userEvent.click(screen.getByRole('button', { name: 'Dismiss' }));
    expect(screen.queryByText(/starts with an even share/)).not.toBeInTheDocument();
  });

  it("keeps the editor open with the server's reason when a save is refused", async () => {
    vi.mocked(updateEvaluationRubric).mockRejectedValue({ response: { data: { message: 'A rubric with this name already exists.' } } });
    open();
    await save();
    expect(await screen.findByRole('alert')).toHaveTextContent('already exists');
    expect(onClose).not.toHaveBeenCalled();
  });
});

it('RubricEditor refreshes the two job opening lists, which show the rubric name (#288)', async () => {
  vi.mocked(updateEvaluationRubric).mockResolvedValue(rubric());
  const { queryClient } = open();
  const stale = watchKeys(queryClient, { jobs: queryKeys.jobs, config: queryKeys.config.jobOpenings, users: queryKeys.users });
  await save();
  await waitFor(() => expect(stale()).toEqual(['jobs', 'config']));
});
