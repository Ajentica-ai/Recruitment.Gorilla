import { afterEach, describe, it, expect, vi, beforeEach } from 'vitest';
import { act, fireEvent, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '../test/renderWithProviders';
import EvaluationForm from './EvaluationForm';
import { queryKeys } from '@/queryKeys';
import { ReadOnlyContext } from '@/maintenance/readOnly';
import { watchKeys } from '../test/staleKeys';

vi.mock('../services/api', () => ({
  saveEvaluation: vi.fn(),
  previewScorecard: vi.fn().mockResolvedValue({ score: null }),
  getInterviewEvaluationRubric: vi.fn().mockResolvedValue(null),
}));
import { saveEvaluation, getInterviewEvaluationRubric, previewScorecard } from '../services/api';

describe('EvaluationForm submit gate', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(saveEvaluation).mockResolvedValue({} as never);
    vi.mocked(getInterviewEvaluationRubric).mockResolvedValue(null as never);
  });

  it('blocks Submit until the rubric is complete', async () => {
    const user = userEvent.setup();
    renderWithProviders(<EvaluationForm interviewId={1} evaluation={null} />);

    await user.click(await screen.findByRole('button', { name: /Submit evaluation/i }));

    // The confirm modal must NOT open, a specific toast appears, and nothing is saved.
    expect(screen.queryByRole('button', { name: /Yes, submit/i })).not.toBeInTheDocument();
    expect(await screen.findByText(/Please rate all/i)).toBeInTheDocument();
    expect(saveEvaluation).not.toHaveBeenCalled();
  });

  it('opens the confirm modal and saves once all 12 ratings + recommendation + overall are set', async () => {
    const user = userEvent.setup();
    renderWithProviders(<EvaluationForm interviewId={1} evaluation={null} />);

    // Click rating "4" on all 12 criteria
    const ratingButtons = await screen.findAllByTitle(/^4 .+ Exceeds Expectations$/);
    expect(ratingButtons).toHaveLength(12);
    for (const btn of ratingButtons) {
      await user.click(btn);
    }

    await user.selectOptions(screen.getByLabelText(/Final recommendation/i), 'Recommended');
    await user.selectOptions(screen.getByLabelText(/Overall rating/i), '4');

    await user.click(screen.getByRole('button', { name: /Submit evaluation/i }));

    const confirm = await screen.findByRole('button', { name: /Yes, submit/i });
    await user.click(confirm);

    await waitFor(() => expect(saveEvaluation).toHaveBeenCalledTimes(1));
    const [interviewId, payload] = vi.mocked(saveEvaluation).mock.calls[0];
    expect(interviewId).toBe(1);
    expect(payload.submit).toBe(true);
    expect(payload.recommendation).toBe('Recommended');
    expect(payload.overallRating).toBe(4);
    expect(payload.items.filter((i: any) => i.rating != null)).toHaveLength(12);
  });
});

describe('EvaluationForm: a draft can always be saved (#191)', () => {
  const customRubric = {
    id: 9, name: 'QA rubric', description: null, isDefault: false, isActive: true, criteriaCount: 1, assignedRolesCount: 1,
    criteria: [{ id: 1, evaluationRubricId: 9, sectionName: 'Testing', key: 'CustomA', label: 'Custom A', hint: null, weight: 1, sortOrder: 1 }],
    createdAt: '2026-10-20T00:00:00Z', updatedAt: '2026-10-20T00:00:00Z',
  };
  const draft = (items: { criterionKey: string; rating: number | null; comment: string | null }[]) => ({
    id: 1, interviewerUserId: 5, interviewerName: 'Ivy', generalAssessment: null, recommendation: null,
    recommendationOther: null, overallRating: null, isSubmitted: false, submittedAt: null, items,
  });

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(saveEvaluation).mockResolvedValue({} as never);
  });

  it('sends only the keys of the rubric on screen, dropping a stale one nobody can see', async () => {
    vi.mocked(getInterviewEvaluationRubric).mockResolvedValue(customRubric as never);
    const user = userEvent.setup();
    renderWithProviders(
      <EvaluationForm
        interviewId={1}
        evaluation={draft([
          { criterionKey: 'StaleKey', rating: 3, comment: 'from an older rubric' },
          { criterionKey: 'CustomA', rating: 4, comment: null },
        ])}
      />,
    );

    await user.click(await screen.findByRole('button', { name: /Save draft/i }));

    await waitFor(() => expect(saveEvaluation).toHaveBeenCalledTimes(1));
    const payload = vi.mocked(saveEvaluation).mock.calls[0][1];
    expect(payload.items.map((i: { criterionKey: string }) => i.criterionKey)).toEqual(['CustomA']);
  });

  it.each([
    ['a 400 with a message', { response: { status: 400, data: { message: "Unknown criterion 'OldKey'." } } }, "Unknown criterion 'OldKey'."],
    ['a 409 with a message', { response: { status: 409, data: { message: 'This interview was cancelled.' } } }, 'This interview was cancelled.'],
    ['a plain-text body', { response: { status: 400, data: 'Please rate every criterion.' } }, 'Please rate every criterion.'],
  ])('shows the server message for %s, not the generic toast', async (_label, rejection, message) => {
    vi.mocked(getInterviewEvaluationRubric).mockResolvedValue(customRubric as never);
    vi.mocked(saveEvaluation).mockRejectedValue(rejection);
    const user = userEvent.setup();
    renderWithProviders(<EvaluationForm interviewId={1} evaluation={draft([])} />);

    await user.click(await screen.findByRole('button', { name: /Save draft/i }));

    expect(await screen.findByText(message)).toBeInTheDocument();
    expect(screen.queryByText('Could not save the evaluation.')).not.toBeInTheDocument();
  });

  it('still says so plainly when the failure carries no message', async () => {
    vi.mocked(getInterviewEvaluationRubric).mockResolvedValue(customRubric as never);
    vi.mocked(saveEvaluation).mockRejectedValue(new Error('network'));
    const user = userEvent.setup();
    renderWithProviders(<EvaluationForm interviewId={1} evaluation={draft([])} />);

    await user.click(await screen.findByRole('button', { name: /Save draft/i }));

    expect(await screen.findByText('Could not save the evaluation.')).toBeInTheDocument();
  });

  it('shows no form, not the built-in criteria, until the rubric has loaded', async () => {
    let resolve: (v: unknown) => void = () => {};
    vi.mocked(getInterviewEvaluationRubric).mockReturnValue(new Promise((r) => { resolve = r; }) as never);
    renderWithProviders(<EvaluationForm interviewId={1} evaluation={null} />);

    expect(screen.getByText(/Loading the evaluation form/)).toBeInTheDocument();
    expect(screen.queryByText(/Rated 0 of 12/)).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Save draft/i })).not.toBeInTheDocument();

    resolve(customRubric);
    expect(await screen.findByText('Custom A')).toBeInTheDocument();
    expect(screen.getByText(/Rated 0 of 1/)).toBeInTheDocument();
  });

  it('counts a comment that is close to the limit, and stops at it (#271)', async () => {
    vi.mocked(getInterviewEvaluationRubric).mockResolvedValue(customRubric as never);
    renderWithProviders(<EvaluationForm interviewId={1} evaluation={draft([{ criterionKey: 'CustomA', rating: 4, comment: 'x'.repeat(999) }]) as never} />);

    const comment = await screen.findByPlaceholderText(/Optional notes or examples/);
    expect(screen.getByText('999 / 1000')).toBeInTheDocument();
    await userEvent.type(comment, 'yz');
    expect(screen.getByText('1000 / 1000')).toBeInTheDocument();

    await userEvent.clear(comment);
    expect(screen.queryByText(/\/ 1000/)).not.toBeInTheDocument();
  });

  it('says what to do when no rubric exists at all (a 404), instead of showing criteria the server refuses (#165)', async () => {
    vi.mocked(getInterviewEvaluationRubric).mockRejectedValue({ isAxiosError: true, response: { status: 404 } });
    renderWithProviders(<EvaluationForm interviewId={1} evaluation={draft([])} />);

    expect(await screen.findByText('No evaluation rubric is set up')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Save draft/i })).not.toBeInTheDocument();
  });

  it('sends the optional notes, and shows the weighted score before submitting (#165)', async () => {
    vi.mocked(getInterviewEvaluationRubric).mockResolvedValue(customRubric as never);
    vi.mocked(previewScorecard).mockResolvedValue({ score: 80, band: 'Strong Hire' } as never);
    const user = userEvent.setup();
    renderWithProviders(<EvaluationForm interviewId={1} evaluation={draft([{ criterionKey: 'CustomA', rating: 4, comment: null }])} />);

    await user.type(await screen.findByLabelText('Strengths'), 'Clear{enter}Fast');
    await user.selectOptions(screen.getByLabelText(/Final recommendation/i), 'Recommended');
    await user.selectOptions(screen.getByLabelText(/Overall rating/i), '4');
    expect(previewScorecard).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: /Submit evaluation/i }));

    expect(await screen.findByText('80.0 out of 100')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: /Yes, submit/i }));
    await waitFor(() => expect(saveEvaluation).toHaveBeenCalledTimes(1));
    expect(vi.mocked(saveEvaluation).mock.calls[0][1]).toMatchObject({ strengths: 'Clear\nFast', concerns: null, redFlags: null, nextSteps: null });
  });

  it('can be submitted when the score preview fails', async () => {
    vi.mocked(getInterviewEvaluationRubric).mockResolvedValue(customRubric as never);
    vi.mocked(previewScorecard).mockRejectedValue(new Error('500'));
    const user = userEvent.setup();
    renderWithProviders(<EvaluationForm interviewId={1} evaluation={draft([{ criterionKey: 'CustomA', rating: 4, comment: null }])} />);
    await user.selectOptions(await screen.findByLabelText(/Final recommendation/i), 'Hold');
    await user.selectOptions(screen.getByLabelText(/Overall rating/i), '3');
    await user.click(screen.getByRole('button', { name: /Submit evaluation/i }));
    await user.click(await screen.findByRole('button', { name: /Yes, submit/i }));
    await waitFor(() => expect(saveEvaluation).toHaveBeenCalledTimes(1));
  });

  it('shows an error panel with Retry, never the built-in form, when the rubric cannot be loaded', async () => {
    vi.mocked(getInterviewEvaluationRubric)
      .mockRejectedValueOnce({ isAxiosError: true, response: { status: 500 } })
      .mockResolvedValue(customRubric as never);
    const user = userEvent.setup();
    renderWithProviders(<EvaluationForm interviewId={1} evaluation={null} />);

    expect(await screen.findByText(/Couldn't load the evaluation form/)).toBeInTheDocument();
    expect(screen.queryByText(/Rated 0 of 12/)).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /Retry/i }));

    expect(await screen.findByText('Custom A')).toBeInTheDocument();
  });
});

it('refreshes the history, the report and the dashboard after a save (#288)', async () => {
  vi.mocked(saveEvaluation).mockResolvedValue({} as never);
  const { queryClient } = renderWithProviders(<EvaluationForm interviewId={1} evaluation={null} />);
  const stale = watchKeys(queryClient, {
    history: queryKeys.interviews.myHistoryPage({ tab: 'completed' }), report: queryKeys.evaluations.report(42),
    kpis: queryKeys.dashboard.kpis, interview: queryKeys.interviews.detail(1), other: queryKeys.interviews.detail(2),
  });
  await userEvent.click(await screen.findByRole('button', { name: /Save draft/i }));
  await waitFor(() => expect(stale()).toEqual(['history', 'report', 'kpis', 'interview']));
});

describe('EvaluationForm saves by itself (#292)', () => {
  const page = queryKeys.interviews.detail(1);
  const refused = (status: number) => ({ isAxiosError: true, response: { status, data: { message: 'No.' } } });
  const sent = () => vi.mocked(saveEvaluation).mock.calls.map(([, payload]) => payload);
  const write = (text: string) => fireEvent.change(screen.getByLabelText(/General assessment/i), { target: { value: text } });
  const wait = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms));
  const open = async () => {
    const view = renderWithProviders(<EvaluationForm interviewId={1} evaluation={null} />);
    view.queryClient.setQueryData(page, { id: 1, myEvaluation: null });
    await wait(100);
    return view;
  };

  beforeEach(() => {
    vi.useFakeTimers();
    vi.mocked(saveEvaluation).mockReset().mockImplementation(async (_id, payload) => ({ ...payload, id: 5 }) as never);
  });
  afterEach(() => vi.useRealTimers());

  it('waits out maintenance mode without trying, then saves what was typed', async () => {
    const form = (readOnly: boolean) => (
      <ReadOnlyContext.Provider value={readOnly}><EvaluationForm interviewId={1} evaluation={null} /></ReadOnlyContext.Provider>
    );
    const { rerender } = renderWithProviders(form(true));
    await wait(100);
    write('Good');
    await wait(60_000);
    expect(saveEvaluation).not.toHaveBeenCalled();
    expect(screen.getByText('Unsaved changes')).toBeInTheDocument();

    rerender(form(false));
    await wait(11_000);
    expect(sent()).toHaveLength(1);
    expect(sent()[0].generalAssessment).toBe('Good');
  });

  it('saves a draft ten seconds after the first change, however much is typed meanwhile, and says so', async () => {
    const { queryClient } = await open();
    await wait(30_000);
    expect(saveEvaluation).not.toHaveBeenCalled(); // nothing was changed

    write('Good');
    expect(screen.getByText('Unsaved changes')).toBeInTheDocument();
    await wait(6_000);
    write('Good start');
    await wait(4_100);

    expect(sent()).toEqual([expect.objectContaining({ generalAssessment: 'Good start', submit: false })]);
    expect(screen.getByText('Saved just now')).toBeInTheDocument();
    expect(queryClient.getQueryData(page)).toMatchObject({ myEvaluation: { generalAssessment: 'Good start' } });
    await wait(60_000);
    expect(saveEvaluation).toHaveBeenCalledTimes(1);
    expect(screen.getByText(/^Saved at /)).toBeInTheDocument();
  });

  it('keeps what is typed during a save for the next one', async () => {
    let finish!: () => void;
    vi.mocked(saveEvaluation).mockImplementationOnce(() => new Promise((resolve) => { finish = () => resolve({} as never); }));
    await open();
    write('One');
    await wait(10_000);
    write('One two');
    await act(async () => finish());
    expect(screen.getByText('Unsaved changes')).toBeInTheDocument();
    await wait(10_100);
    expect(sent().map((p) => p.generalAssessment)).toEqual(['One', 'One two']);
  });

  it('tries again after a failure, and stops when the server refuses until a save by hand works', async () => {
    vi.mocked(saveEvaluation).mockRejectedValueOnce(refused(500)).mockRejectedValueOnce(refused(409));
    await open();
    write('One');
    await wait(10_100);
    expect(screen.getByRole('alert')).toHaveTextContent('Trying again shortly');
    await wait(10_100);
    expect(screen.getByRole('alert')).toHaveTextContent('not being saved');
    await wait(60_000);
    expect(saveEvaluation).toHaveBeenCalledTimes(2);

    fireEvent.click(screen.getByRole('button', { name: 'Save draft' }));
    await wait(100);
    expect(screen.getByText('Saved just now')).toBeInTheDocument();
    write('One two');
    await wait(10_100);
    expect(saveEvaluation).toHaveBeenCalledTimes(4);
  });

  it('does not put a late answer into the page someone else may have loaded since', async () => {
    let finish!: () => void;
    vi.mocked(saveEvaluation).mockImplementationOnce(() => new Promise((resolve) => { finish = () => resolve({ generalAssessment: 'One' } as never); }));
    const { queryClient, unmount } = await open();
    write('One');
    await wait(10_000);
    unmount();
    queryClient.setQueryData(page, { id: 1, myEvaluation: null });
    await act(async () => finish());
    await wait(100);
    expect(queryClient.getQueryData(page)).toBeUndefined();
  });

  it('waits while "Other" has no text, which the server refuses', async () => {
    await open();
    fireEvent.change(screen.getByLabelText(/Final recommendation/i), { target: { value: 'Other' } });
    await wait(30_000);
    expect(saveEvaluation).not.toHaveBeenCalled();
    fireEvent.change(screen.getByLabelText(/Please specify/i), { target: { value: 'Another team' } });
    await wait(10_100);
    expect(sent()).toEqual([expect.objectContaining({ recommendation: 'Other', recommendationOther: 'Another team' })]);
  });

  it('counts a rating given and taken back as no change', async () => {
    await open();
    const star = screen.getAllByTitle(/^4 .+ Exceeds Expectations$/)[0];
    fireEvent.click(star);
    expect(screen.getByText('Unsaved changes')).toBeInTheDocument();
    fireEvent.click(star);
    expect(screen.queryByText('Unsaved changes')).not.toBeInTheDocument();
  });
});
