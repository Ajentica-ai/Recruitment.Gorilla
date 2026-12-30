import { describe, it, expect, vi, beforeEach } from 'vitest';
import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '../../test/renderWithProviders';
import DraftReviewWorkspace from './DraftReviewWorkspace';
import type { CandidateDraft, CandidateDraftListItem, PagedDraftsResult } from '../../types';
import { queryKeys } from '@/queryKeys';
import { watchKeys } from '../../test/staleKeys';

vi.mock('../../services/api', () => ({
  getCandidateDrafts: vi.fn(),
  getCandidateDraft: vi.fn(),
  getDraftBatches: vi.fn().mockResolvedValue([]),
  getActiveRoleOptions: vi.fn().mockResolvedValue([]),
  getActiveSourceOptions: vi.fn().mockResolvedValue([]),
  updateCandidateDraft: vi.fn(),
  estimateDraftExperience: vi.fn().mockResolvedValue({ relevantExperience: null }),
  approveCandidateDraft: vi.fn(),
  bulkApproveCandidateDrafts: vi.fn(),
  discardCandidateDraft: vi.fn(),
  bulkDiscardCandidateDrafts: vi.fn(),
  deleteCandidateDraft: vi.fn(),
  bulkDeleteCandidateDrafts: vi.fn(),
}));
import {
  getCandidateDrafts,
  getCandidateDraft,
  deleteCandidateDraft,
  bulkApproveCandidateDrafts,
  bulkDeleteCandidateDrafts,
  bulkDiscardCandidateDrafts,
  discardCandidateDraft,
  approveCandidateDraft,
  updateCandidateDraft,
  estimateDraftExperience,
  getActiveRoleOptions,
  getActiveSourceOptions,
} from '../../services/api';

const item = (id: number, status: string): CandidateDraftListItem => ({
  id, fullName: `Person ${id}`, email: `p${id}@test.com`, phone: null, currentTitle: null,
  relevantExperience: null, skills: null, roleAppliedOptionId: null, roleAppliedOptionName: null,
  originalFileName: `cv${id}.pdf`, storedFileName: `s${id}.pdf`, fileType: 'PDF', fileSizeBytes: 100,
  status, batchId: null, batchName: null, createdAt: '2026-01-01T00:00:00Z',
});

const page = (items: CandidateDraftListItem[]): PagedDraftsResult => ({
  items, totalCount: items.length, page: 1, pageSize: 50, totalPages: 1,
  totalPending: 0, totalApproved: 0, totalDiscarded: items.length, nextCursor: null,
});

const detail = (i: CandidateDraftListItem): CandidateDraft => ({
  ...i, linkedInUrl: null, githubUrl: null, portfolioUrl: null, summary: null, sourceOptionId: null,
  sourceOptionName: null, sourceDetail: null, uploadedByUserId: null, uploadedByUserName: null,
  updatedAt: i.createdAt,
}) as unknown as CandidateDraft;

describe('DraftReviewWorkspace deleting discarded drafts', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    // Pending tab is empty; the Discarded tab holds two drafts.
    vi.mocked(getCandidateDrafts).mockImplementation(async (params) =>
      params?.status === 'Discarded' ? page([item(1, 'Discarded'), item(2, 'Discarded')]) : page([]),
    );
    vi.mocked(getCandidateDraft).mockImplementation(async (id) => detail(item(id, 'Discarded')));
    vi.mocked(deleteCandidateDraft).mockResolvedValue(undefined);
    vi.mocked(bulkDeleteCandidateDrafts).mockResolvedValue({ deletedCount: 2 });
  });

  const openDiscardedTab = async () => {
    const user = userEvent.setup();
    renderWithProviders(<DraftReviewWorkspace />);
    await user.click(await screen.findByRole('radio', { name: /Discarded/ }));
    return user;
  };

  it('offers Delete Draft (not Discard) for a discarded draft and deletes only after confirming', async () => {
    const user = await openDiscardedTab();

    const del = await screen.findByTitle('Delete Draft permanently');
    expect(screen.queryByTitle('Discard Draft')).not.toBeInTheDocument();

    await user.click(del);
    expect(deleteCandidateDraft).not.toHaveBeenCalled();
    await user.click(await screen.findByRole('button', { name: 'Delete permanently' }));

    await waitFor(() => expect(deleteCandidateDraft).toHaveBeenCalledWith(1));
  });

  it('bulk deletes the selected discarded drafts after confirming', async () => {
    const user = await openDiscardedTab();

    await user.click(await screen.findByRole('checkbox', { name: 'Select Person 1' }));
    await user.click(screen.getByRole('checkbox', { name: 'Select Person 2' }));
    await user.click(await screen.findByRole('button', { name: /Delete Selected/ }));
    await user.click(await screen.findByRole('button', { name: 'Delete permanently' }));

    await waitFor(() => expect(bulkDeleteCandidateDrafts).toHaveBeenCalledWith({ draftIds: [1, 2] }));
  });

  it('keeps Discard (and no Delete) for a pending draft', async () => {
    vi.mocked(getCandidateDrafts).mockImplementation(async () => page([item(3, 'Pending')]));
    vi.mocked(getCandidateDraft).mockImplementation(async (id) => detail(item(id, 'Pending')));
    renderWithProviders(<DraftReviewWorkspace />);

    expect(await screen.findByTitle('Discard Draft')).toBeInTheDocument();
    expect(screen.queryByTitle('Delete Draft permanently')).not.toBeInTheDocument();
  });
});

describe('DraftReviewWorkspace relevant experience', () => {
  const openPending = async (relevantExperience: string | null) => {
    vi.mocked(getCandidateDrafts).mockImplementation(async () => page([item(7, 'Pending')]));
    vi.mocked(getCandidateDraft).mockImplementation(
      async (id) => ({ ...detail(item(id, 'Pending')), relevantExperience }) as CandidateDraft,
    );
    renderWithProviders(<DraftReviewWorkspace />);
    return screen.findByLabelText('Relevant experience');
  };

  it('shows the parsed value as selected', async () => {
    const group = await openPending('8+ Years');
    expect(within(group).getByRole('radio', { name: '8+ Years' })).toBeChecked();
  });

  it('offers the 2-3 Years band and shows it as selected', async () => {
    const group = await openPending('2-3 Years');
    expect(within(group).getByRole('radio', { name: '2-3 Years' })).toBeChecked();
  });

  it('does not invent a 3-5 Years default when nothing was parsed', async () => {
    const group = await openPending(null);
    expect(within(group).getByRole('radio', { name: '3-5 Years' })).not.toBeChecked();
    expect(screen.getByLabelText('Relevant experience, free text')).toHaveValue('');
  });

  it('explains why the role field is empty when no opening is available (#169)', async () => {
    // Approving a draft files the candidate against an opening, so the same dead end applies.
    // The module-level mock returns no openings.
    await openPending('3-5 Years');

    expect(await screen.findByText(/You are not assigned to a job opening/i)).toBeInTheDocument();
  });
});

describe('DraftReviewWorkspace relevant experience follows the roles', () => {
  const role = {
    jobTitle: 'Engineer',
    company: 'Alpha',
    duration: 'Jan 2010 - Dec 2011',
    startMonth: '2010-01',
    endMonth: '2011-12',
  };

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(getCandidateDrafts).mockImplementation(async () => page([item(7, 'Pending')]));
    vi.mocked(getCandidateDraft).mockImplementation(
      async (id) =>
        ({ ...detail(item(id, 'Pending')), relevantExperience: '1-2 Years', experiences: [role] }) as CandidateDraft,
    );
    // Stands in for the server: one role is 1-2 Years, two or more is 3-5 Years.
    vi.mocked(estimateDraftExperience).mockImplementation(async (roles) => ({
      relevantExperience: roles.length >= 2 ? '3-5 Years' : '1-2 Years',
    }));
  });

  const addSecondRole = async () => {
    fireEvent.click(screen.getByRole('button', { name: /Add Experience/ }));
    const dates = await screen.findAllByLabelText('Duration / Dates');
    fireEvent.change(dates[1], { target: { value: 'Jan 2020 - Dec 2021' } });
  };

  const lastEstimateSettled = () =>
    act(async () => {
      await vi.mocked(estimateDraftExperience).mock.results.at(-1)?.value;
    });

  it('refreshes the value when a role is added and the field still follows the estimate', async () => {
    renderWithProviders(<DraftReviewWorkspace />);
    const group = await screen.findByLabelText('Relevant experience');
    await waitFor(() => expect(estimateDraftExperience).toHaveBeenCalled());
    await lastEstimateSettled();
    expect(within(group).getByRole('radio', { name: '1-2 Years' })).toBeChecked();

    await addSecondRole();

    await waitFor(
      () => expect(within(group).getByRole('radio', { name: '3-5 Years' })).toBeChecked(),
      { timeout: 3000 },
    );
  });

  it('leaves a value the reviewer picked by hand alone', async () => {
    renderWithProviders(<DraftReviewWorkspace />);
    const group = await screen.findByLabelText('Relevant experience');
    await waitFor(() => expect(estimateDraftExperience).toHaveBeenCalled());
    await lastEstimateSettled();

    fireEvent.click(within(group).getByRole('radio', { name: '8+ Years' }));
    await addSecondRole();

    await waitFor(
      () =>
        expect(estimateDraftExperience).toHaveBeenLastCalledWith(
          expect.arrayContaining([expect.objectContaining({ duration: 'Jan 2020 - Dec 2021' })]),
        ),
      { timeout: 3000 },
    );
    await lastEstimateSettled();
    expect(within(group).getByRole('radio', { name: '8+ Years' })).toBeChecked();
  });

  it('sends retyped dates as text so the server does not read the months parsed earlier', async () => {
    renderWithProviders(<DraftReviewWorkspace />);
    await screen.findByLabelText('Relevant experience');
    const dates = await screen.findAllByLabelText('Duration / Dates');

    fireEvent.change(dates[0], { target: { value: 'Jan 2012 - Dec 2013' } });

    await waitFor(
      () =>
        expect(estimateDraftExperience).toHaveBeenLastCalledWith([
          { duration: 'Jan 2012 - Dec 2013', startMonth: null, endMonth: null },
        ]),
      { timeout: 3000 },
    );
  });
});

const listItem: CandidateDraftListItem = {
  id: 7,
  fullName: 'Arif Hossain',
  email: 'arif.hossain@example.com',
  phone: null,
  currentTitle: 'Backend Engineer',
  relevantExperience: '3-5 Years',
  skills: null,
  roleAppliedOptionId: 5,
  roleAppliedOptionName: 'Backend Engineer',
  originalFileName: 'arif.pdf',
  storedFileName: 'stored-arif.pdf',
  fileType: 'PDF',
  fileSizeBytes: 1024,
  status: 'Pending',
  batchId: null,
  batchName: null,
  createdAt: '2026-10-01T00:00:00Z',
};

const draft: CandidateDraft = {
  ...listItem,
  summary: null,
  linkedInUrl: null,
  githubUrl: null,
  portfolioUrl: null,
  sourceOptionId: null,
  sourceOptionName: null,
  sourceDetail: null,
  uploadedByUserId: null,
  uploadedByUserName: null,
  updatedAt: '2026-10-01T00:00:00Z',
  educations: [],
  experiences: [],
};

const setupUser = () => userEvent.setup({ delay: null });

/**
 * Fields are filled with a single change event rather than `user.type`. This workspace is a very
 * large component, and a per-character re-render of it blew past Vitest's 5s default timeout
 * whenever the suite ran in parallel. These tests assert the approve payload and the validation
 * rules, not keystroke handling, so one event per field loses no coverage.
 */
function setField(label: RegExp | string, value: string) {
  fireEvent.change(screen.getByLabelText(label), { target: { value } });
}

/** Ticks the referral checkbox and fills the referrer fields it reveals. */
async function fillReferral(
  user: ReturnType<typeof userEvent.setup>,
  over: { name?: string; email?: string; employeeId?: string } = {},
) {
  await user.click(await screen.findByLabelText('Referred by an employee'));
  const { name = 'Nusrat Jahan', email = 'nusrat@ajentica.ai', employeeId = 'AJ-412' } = over;
  if (name) setField(/Referrer Name/i, name);
  if (email) setField(/Referrer Email/i, email);
  if (employeeId) setField(/Employee ID/i, employeeId);
}

const approve = () => screen.getByRole('button', { name: /Approve/i });

describe('DraftReviewWorkspace referral capture', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(getCandidateDrafts).mockResolvedValue({
      items: [listItem],
      totalCount: 1,
      page: 1,
      pageSize: 50,
      totalPages: 1,
      totalPending: 1,
      totalApproved: 0,
      totalDiscarded: 0,
      nextCursor: null,
    });
    vi.mocked(getCandidateDraft).mockResolvedValue(draft);
    vi.mocked(getActiveRoleOptions).mockResolvedValue([
      {
        id: 5,
        name: 'Backend Engineer',
        sortOrder: 1,
        isActive: true,
        location: null,
        department: null,
        priority: null,
        createdAt: '2026-01-01T00:00:00Z',
        endDate: '2027-12-31T00:00:00Z',
        title: 'Backend Engineer',
        recruiters: [],
      },
    ]);
    vi.mocked(getActiveSourceOptions).mockResolvedValue([
      { id: 1, name: 'Employee referral', sortOrder: 1, isActive: true },
    ]);
    vi.mocked(approveCandidateDraft).mockResolvedValue({
      message: 'Candidate approved & created successfully!',
      candidateId: 99,
    } as Awaited<ReturnType<typeof approveCandidateDraft>>);
  });

  it('hides the referrer fields until the box is ticked', async () => {
    renderWithProviders(<DraftReviewWorkspace />);

    expect(await screen.findByLabelText('Referred by an employee')).toBeInTheDocument();
    expect(screen.queryByLabelText(/Referrer Name/i)).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/Referrer Email/i)).not.toBeInTheDocument();
  });

  it('sends the referral on the approve payload', async () => {
    const user = setupUser();
    renderWithProviders(<DraftReviewWorkspace />);

    await fillReferral(user);
    await user.click(approve());

    await waitFor(() => expect(approveCandidateDraft).toHaveBeenCalled());
    expect(vi.mocked(approveCandidateDraft).mock.calls[0][0]).toBe(7);
    expect(vi.mocked(approveCandidateDraft).mock.calls[0][1]).toMatchObject({
      isReferred: true,
      referenceName: 'Nusrat Jahan',
      referenceEmail: 'nusrat@ajentica.ai',
      referenceEmployeeId: 'AJ-412',
    });
  });

  it('nulls the referrer sub-fields when the box is left unticked', async () => {
    const user = setupUser();
    renderWithProviders(<DraftReviewWorkspace />);

    await user.click(await screen.findByRole('button', { name: /Approve/i }));

    await waitFor(() => expect(approveCandidateDraft).toHaveBeenCalled());
    expect(vi.mocked(approveCandidateDraft).mock.calls[0][1]).toMatchObject({
      isReferred: false,
      referenceName: null,
      referenceEmail: null,
      referenceEmployeeId: null,
    });
  });

  it('blocks approval when the referrer name is missing', async () => {
    const user = setupUser();
    renderWithProviders(<DraftReviewWorkspace />);

    await fillReferral(user, { name: '' });
    await user.click(approve());

    expect(await screen.findByText(/Reference name is required/i)).toBeInTheDocument();
    expect(approveCandidateDraft).not.toHaveBeenCalled();
  });

  it('blocks approval when the referrer email is malformed', async () => {
    const user = setupUser();
    renderWithProviders(<DraftReviewWorkspace />);

    await fillReferral(user, { email: 'not-an-email' });
    await user.click(approve());

    expect(await screen.findByText(/valid reference email is required/i)).toBeInTheDocument();
    expect(approveCandidateDraft).not.toHaveBeenCalled();
  });

  it('clears a referrer field error as soon as the field is corrected', async () => {
    const user = setupUser();
    renderWithProviders(<DraftReviewWorkspace />);

    await fillReferral(user, { name: '' });
    await user.click(approve());
    expect(await screen.findByText(/Reference name is required/i)).toBeInTheDocument();

    setField(/Referrer Name/i, 'Nusrat Jahan');
    await waitFor(() =>
      expect(screen.queryByText(/Reference name is required/i)).not.toBeInTheDocument(),
    );
  });
});

describe('DraftReviewWorkspace scan notice (#260)', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(getCandidateDrafts).mockResolvedValue({
      items: [listItem],
      totalCount: 1,
      page: 1,
      pageSize: 50,
      totalPages: 1,
      totalPending: 1,
      totalApproved: 0,
      totalDiscarded: 0,
      nextCursor: null,
    });
    vi.mocked(getActiveRoleOptions).mockResolvedValue([]);
    vi.mocked(getActiveSourceOptions).mockResolvedValue([]);
  });

  it('warns the reviewer when the fields were read from a scan with OCR', async () => {
    vi.mocked(getCandidateDraft).mockResolvedValue({ ...draft, readFromScan: true });
    renderWithProviders(<DraftReviewWorkspace />);

    expect(await screen.findByText(/Read from a scan \(OCR\): check every field/i)).toBeInTheDocument();
  });

  it('shows no scan notice for an ordinary draft', async () => {
    vi.mocked(getCandidateDraft).mockResolvedValue({ ...draft, readFromScan: false });
    renderWithProviders(<DraftReviewWorkspace />);

    await screen.findByText(/Added /i);
    expect(screen.queryByText(/Read from a scan/i)).not.toBeInTheDocument();
  });
});

describe('DraftReviewWorkspace: a draft is approved once (#268)', () => {
  const ready = (status: string) => ({ ...detail(item(1, status)), roleAppliedOptionId: 4, relevantExperience: '3-5 Years' }) as CandidateDraft;
  const open = async (status: string) => {
    vi.mocked(getCandidateDrafts).mockImplementation(async () => page([item(1, status)]));
    vi.mocked(getCandidateDraft).mockImplementation(async () => ready(status));
    vi.mocked(getActiveRoleOptions).mockResolvedValue([
      { id: 4, name: 'Backend', sortOrder: 1, isActive: true, endDate: '2099-01-01T00:00:00Z' },
    ] as never);
    renderWithProviders(<DraftReviewWorkspace />);
    await waitFor(() => expect(screen.getByDisplayValue('Person 1')).toBeInTheDocument());
  };
  const ctrlEnter = () => fireEvent.keyDown(window, { key: 'Enter', ctrlKey: true });

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(estimateDraftExperience).mockResolvedValue({ relevantExperience: null });
  });

  it('sends one approval however often Ctrl+Enter is pressed, and holds the other actions back', async () => {
    vi.mocked(approveCandidateDraft).mockReturnValue(new Promise(() => {}));
    await open('Pending');
    ctrlEnter();
    await waitFor(() => expect(approveCandidateDraft).toHaveBeenCalledTimes(1));
    ctrlEnter();
    ctrlEnter();
    expect(approveCandidateDraft).toHaveBeenCalledTimes(1);
    expect(screen.getByTitle(/Approve and create candidate/)).toBeDisabled();
    expect(screen.getByTitle('Save Changes')).toBeDisabled();
    expect(screen.getByTitle('Discard Draft')).toBeDisabled();
  });

  it.each(['Approved', 'Discarded'])('offers no approve, save or discard on a draft that is %s', async (status) => {
    await open(status);
    ctrlEnter();
    expect(approveCandidateDraft).not.toHaveBeenCalled();
    expect(screen.queryByTitle(/Approve and create candidate/)).not.toBeInTheDocument();
    expect(screen.queryByTitle('Save Changes')).not.toBeInTheDocument();
    expect(screen.queryByTitle('Discard Draft')).not.toBeInTheDocument();
  });

  it('shows why and reloads the list when someone else finished the draft first', async () => {
    vi.mocked(approveCandidateDraft).mockRejectedValue({ response: { status: 409, data: 'This draft has already been approved.' } });
    await open('Pending');
    const before = vi.mocked(getCandidateDrafts).mock.calls.length;
    ctrlEnter();
    expect(await screen.findByText('This draft has already been approved.')).toBeInTheDocument();
    await waitFor(() => expect(vi.mocked(getCandidateDrafts).mock.calls.length).toBeGreaterThan(before));
  });
});

describe('DraftReviewWorkspace: duplicates and skipped drafts (#269)', () => {
  const ready = (id: number) => ({ ...detail(item(id, 'Pending')), roleAppliedOptionId: 4, relevantExperience: '3-5 Years' }) as CandidateDraft;
  const existing = { id: 77, fullName: 'Ada First' } as never;
  const open = async () => {
    renderWithProviders(<DraftReviewWorkspace />);
    await waitFor(() => expect(screen.getByDisplayValue('Person 1')).toBeInTheDocument());
  };
  const approve = () => userEvent.click(screen.getByTitle(/Approve and create candidate/));

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(estimateDraftExperience).mockResolvedValue({ relevantExperience: null });
    vi.mocked(getCandidateDrafts).mockImplementation(async () => page([item(1, 'Pending'), item(2, 'Pending')]));
    vi.mocked(getCandidateDraft).mockImplementation(async (id) => ready(id));
    vi.mocked(getActiveRoleOptions).mockResolvedValue([
      { id: 4, name: 'Backend', sortOrder: 1, isActive: true, endDate: '2099-01-01T00:00:00Z' },
    ] as never);
    vi.mocked(approveCandidateDraft).mockResolvedValue({ kind: 'duplicate', duplicate: { message: 'A candidate with this email exists.', existing } });
  });

  it('warns about a duplicate, links to it, and approves only when told to', async () => {
    await open();
    await approve();
    expect(await screen.findByText(/A candidate with this email exists/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Open Ada First' })).toHaveAttribute('href', '/candidates/77');
    expect(vi.mocked(approveCandidateDraft).mock.calls[0][1]).toMatchObject({ allowDuplicate: false });

    vi.mocked(approveCandidateDraft).mockResolvedValue({ kind: 'approved', candidateId: 9, message: 'Created.' });
    await userEvent.click(screen.getByRole('button', { name: 'Approve anyway' }));
    await waitFor(() => expect(vi.mocked(approveCandidateDraft).mock.calls[1][1]).toMatchObject({ allowDuplicate: true }));
    await waitFor(() => expect(screen.queryByText(/A candidate with this email exists/)).not.toBeInTheDocument());
  });

  it('names nobody when the reviewer may not open the duplicate, and forgets it when the email changes', async () => {
    vi.mocked(approveCandidateDraft).mockResolvedValue({ kind: 'duplicate', duplicate: { message: 'Exists.', existing: null } });
    await open();
    await approve();
    expect(await screen.findByText('Exists.')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /^Open / })).not.toBeInTheDocument();
    await userEvent.type(screen.getByDisplayValue('p1@test.com'), 'x');
    expect(screen.queryByText('Exists.')).not.toBeInTheDocument();
  });

  it('lists what a bulk approval skipped, opens one, and can be dismissed', async () => {
    vi.mocked(bulkApproveCandidateDrafts).mockResolvedValue({
      approvedCount: 1, candidateIds: [5],
      skipped: [{ draftId: 2, name: 'Person 2', reason: 'Email already exists.' }, { draftId: 99, name: null, reason: 'Not available.' }],
    });
    await open();
    await userEvent.click(screen.getByRole('checkbox', { name: 'Select Person 2' }));
    await userEvent.click(await screen.findByRole('button', { name: /Approve Selected/ }));
    await userEvent.click(await screen.findByRole('button', { name: /^Approve \d+ drafts?$/ }));

    const panel = await screen.findByRole('region', { name: 'Drafts that were not approved' });
    expect(within(panel).getByText('2 drafts were not approved')).toBeInTheDocument();
    expect(within(panel).getByText('Email already exists.')).toBeInTheDocument();
    expect(within(panel).getByText('Draft 99')).toBeInTheDocument();
    await userEvent.click(within(panel).getByRole('button', { name: 'Person 2' }));
    await waitFor(() => expect(screen.getByDisplayValue('Person 2')).toBeInTheDocument());
    await userEvent.click(within(panel).getByRole('button', { name: 'Dismiss' }));
    expect(screen.queryByRole('region', { name: 'Drafts that were not approved' })).not.toBeInTheDocument();
  });
});

describe('DraftReviewWorkspace: unsaved changes and shortcuts (#286)', () => {
  const ready = (id: number) => ({ ...detail(item(id, 'Pending')), roleAppliedOptionId: 4, relevantExperience: '3-5 Years' }) as CandidateDraft;
  const name = () => screen.getByLabelText(/Full Name/i);
  const open = async () => {
    renderWithProviders(<DraftReviewWorkspace />);
    await waitFor(() => expect(name()).toHaveValue('Person 1'));
  };
  const shortcut = (key: string) => userEvent.keyboard(`{Control>}{${key}}{/Control}`);
  const question = () => screen.queryByRole('dialog', { name: 'Discard unsaved changes?' });

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(estimateDraftExperience).mockResolvedValue({ relevantExperience: null });
    vi.mocked(getCandidateDrafts).mockImplementation(async () => page([item(1, 'Pending'), item(2, 'Pending')]));
    vi.mocked(getCandidateDraft).mockImplementation(async (id) => ready(id));
    vi.mocked(updateCandidateDraft).mockImplementation(async (id, payload) => ({ ...ready(id), ...payload }) as CandidateDraft);
    vi.mocked(approveCandidateDraft).mockReturnValue(new Promise(() => {}));
    vi.mocked(getActiveRoleOptions).mockResolvedValue([
      { id: 4, name: 'Backend', sortOrder: 1, isActive: true, endDate: '2099-01-01T00:00:00Z' },
    ] as never);
  });

  it('leaves Ctrl with the arrows and Enter to the field while typing in it', async () => {
    await open();
    await userEvent.type(name(), ' Jr');
    await shortcut('ArrowRight');
    await shortcut('Enter');

    expect(name()).toHaveValue('Person 1 Jr');
    expect(question()).not.toBeInTheDocument();
    expect(approveCandidateDraft).not.toHaveBeenCalled();
  });

  it('moves through the queue without asking when nothing was changed', async () => {
    await open();
    await shortcut('ArrowRight');
    await waitFor(() => expect(name()).toHaveValue('Person 2'));
    await shortcut('ArrowLeft');
    await waitFor(() => expect(name()).toHaveValue('Person 1'));
    expect(question()).not.toBeInTheDocument();
  });

  it.each([
    ['a click in the list', () => userEvent.click(screen.getByText('Person 2'))],
    ['the shortcut', async () => { act(() => (document.activeElement as HTMLElement).blur()); await shortcut('ArrowRight'); }],
  ])('asks before %s drops unsaved changes, and holds the shortcuts meanwhile', async (_how, leave) => {
    await open();
    await userEvent.type(name(), ' Jr');
    await leave();

    expect(question()).toBeInTheDocument();
    await shortcut('Enter');
    expect(approveCandidateDraft).not.toHaveBeenCalled();
    await userEvent.click(screen.getByRole('button', { name: 'Keep editing' }));
    expect(name()).toHaveValue('Person 1 Jr');

    await leave();
    await userEvent.click(screen.getByRole('button', { name: 'Discard changes' }));
    await waitFor(() => expect(name()).toHaveValue('Person 2'));
    await userEvent.click(screen.getByText('Person 1'));
    await waitFor(() => expect(name()).toHaveValue('Person 1')); // discarded means gone
  });

  it('does not ask once the changes are saved, or typed and taken back', async () => {
    await open();
    await userEvent.type(name(), 'x{Backspace}');
    await userEvent.type(screen.getByLabelText(/Phone/i), '1{Backspace}');
    await userEvent.click(screen.getByText('Person 2'));
    await waitFor(() => expect(name()).toHaveValue('Person 2'));

    await userEvent.type(name(), ' Jr');
    await userEvent.click(screen.getByTitle('Save Changes'));
    await screen.findByText('Draft changes saved.');
    await userEvent.click(screen.getByText('Person 1'));
    await waitFor(() => expect(name()).toHaveValue('Person 1'));
    expect(question()).not.toBeInTheDocument();
  });

  it('still asks after saving when a referral was entered, because only an approval sends it', async () => {
    await open();
    await userEvent.click(screen.getByRole('checkbox', { name: /referred/i }));
    await userEvent.click(screen.getByTitle('Save Changes'));
    await screen.findByText('Draft changes saved.');
    await userEvent.click(screen.getByText('Person 2'));
    expect(question()).toBeInTheDocument();
  });

  it('keeps unsaved changes on screen when a filter takes the draft out of the list', async () => {
    await open();
    await userEvent.type(name(), ' Jr');
    vi.mocked(getCandidateDrafts).mockImplementation(async () => page([item(2, 'Pending')]));
    await userEvent.type(screen.getByRole('searchbox', { name: 'Search drafts' }), 'P');

    await waitFor(() => expect(screen.queryByRole('checkbox', { name: 'Select Person 1' })).not.toBeInTheDocument());
    expect(name()).toHaveValue('Person 1 Jr');
  });

  it('lists the shortcuts next to the search', async () => {
    await open();
    act(() => screen.getByRole('button', { name: 'Keyboard shortcuts' }).focus());
    expect(await screen.findByRole('tooltip')).toHaveTextContent(/Enter Approve.*Previous draft.*Next draft/);
  });
});

it('DraftReviewWorkspace shows a failed load as a failure, not as everything reviewed (#287)', async () => {
  vi.mocked(getCandidateDrafts).mockRejectedValue(new Error('500'));
  renderWithProviders(<DraftReviewWorkspace />);
  expect(await screen.findByRole('alert')).toHaveTextContent("Couldn't load the drafts");
  expect(screen.queryByText(/have been reviewed and approved/)).not.toBeInTheDocument();
});

it.each(['one', 'several'])('DraftReviewWorkspace refreshes the dashboard and analytics after approving %s (#288)', async (many) => {
  vi.clearAllMocks();
  vi.mocked(estimateDraftExperience).mockResolvedValue({ relevantExperience: null });
  vi.mocked(getCandidateDrafts).mockImplementation(async () => page([item(1, 'Pending')]));
  vi.mocked(getCandidateDraft).mockResolvedValue({ ...detail(item(1, 'Pending')), roleAppliedOptionId: 4 } as CandidateDraft);
  vi.mocked(getActiveRoleOptions).mockResolvedValue([{ id: 4, name: 'Backend', sortOrder: 1, isActive: true, endDate: '2099-01-01T00:00:00Z' }] as never);
  vi.mocked(approveCandidateDraft).mockResolvedValue({ kind: 'approved', candidateId: 9, message: 'Created.' });
  vi.mocked(bulkApproveCandidateDrafts).mockResolvedValue({ approvedCount: 1, candidateIds: [9], skipped: [] });
  const { queryClient } = renderWithProviders(<DraftReviewWorkspace />);
  await screen.findByDisplayValue('Person 1');
  const stale = watchKeys(queryClient, {
    kpis: queryKeys.dashboard.kpis, analytics: queryKeys.analytics.summary({ preset: '30d' }), candidates: queryKeys.candidates.list({ page: 1 }),
  });

  if (many === 'several') {
    await userEvent.click(screen.getByRole('checkbox', { name: 'Select Person 1' }));
    await userEvent.click(await screen.findByRole('button', { name: /Approve Selected/ }));
    await userEvent.click(await screen.findByRole('button', { name: /^Approve \d+ drafts?$/ }));
  } else await userEvent.click(screen.getByTitle(/Approve and create candidate/));

  await waitFor(() => expect(stale()).toEqual(['kpis', 'analytics', 'candidates']));
});

describe('DraftReviewWorkspace asks before approving or discarding (#294)', () => {
  const open = async () => {
    vi.clearAllMocks();
    vi.mocked(estimateDraftExperience).mockResolvedValue({ relevantExperience: null });
    vi.mocked(getActiveRoleOptions).mockResolvedValue([{ id: 4, name: 'Backend', sortOrder: 1, isActive: true, endDate: '2099-01-01T00:00:00Z' }] as never);
    vi.mocked(getCandidateDrafts).mockImplementation(async () => page([item(1, 'Pending'), item(2, 'Pending'), item(3, 'Approved')]));
    vi.mocked(getCandidateDraft).mockImplementation(async (id) => ({ ...detail(item(id, 'Pending')), roleAppliedOptionId: 4 }) as CandidateDraft);
    vi.mocked(bulkApproveCandidateDrafts).mockResolvedValue({ approvedCount: 2, candidateIds: [8, 9], skipped: [] });
    vi.mocked(bulkDiscardCandidateDrafts).mockResolvedValue({ discardedCount: 2 });
    vi.mocked(discardCandidateDraft).mockResolvedValue(undefined as never);
    renderWithProviders(<DraftReviewWorkspace />);
    await screen.findByDisplayValue('Person 1');
  };
  const selectAll = async () => userEvent.click(screen.getByRole('button', { name: 'Select all' }));
  const click = async (name: string | RegExp) => userEvent.click(await screen.findByRole('button', { name }));
  const gone = () => waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

  it('Approve Selected: counts only the pending ones and warns about unsaved changes', async () => {
    await open();
    await userEvent.type(screen.getByDisplayValue('Person 1'), ' Jr');
    await selectAll();
    await click(/Approve Selected/);
    const dialog = screen.getByRole('dialog', { name: 'Approve 2 drafts?' });
    expect(dialog).toHaveTextContent('2 candidates will be created.');
    expect(dialog).toHaveTextContent('Your unsaved changes to Person 1 Jr are not included.');
    await click('Cancel');
    await gone();
    expect(bulkApproveCandidateDrafts).not.toHaveBeenCalled();

    await click(/Approve Selected/);
    await click('Approve 2 drafts');
    expect(bulkApproveCandidateDrafts).toHaveBeenCalledTimes(1);
    await gone();
  });

  it('Discard Selected', async () => {
    await open();
    await selectAll();
    await click('Discard Selected');
    expect(screen.getByRole('dialog', { name: 'Discard 2 drafts?' })).toBeInTheDocument();
    expect(bulkDiscardCandidateDrafts).not.toHaveBeenCalled();
    await click('Discard');
    expect(bulkDiscardCandidateDrafts).toHaveBeenCalledTimes(1);
    await gone();
  });

  it('Discard Draft: names the person', async () => {
    await open();
    await userEvent.click(screen.getByTitle('Discard Draft'));
    expect(screen.getByRole('dialog', { name: 'Discard this draft?' })).toHaveTextContent('The draft for Person 1 moves to the Discarded tab');
    expect(discardCandidateDraft).not.toHaveBeenCalled();
    await click('Discard');
    expect(discardCandidateDraft).toHaveBeenCalledWith(1);
    await gone();
  });
});
