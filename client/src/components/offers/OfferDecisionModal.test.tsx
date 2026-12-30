import { expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { queryKeys } from '@/queryKeys';
import { renderWithProviders } from '../../test/renderWithProviders';
import { watchKeys } from '../../test/staleKeys';
import OfferDecisionModal from './OfferDecisionModal';
import type { Offer } from '../../types';

vi.mock('../../services/api', () => ({ recordOfferDecision: vi.fn().mockResolvedValue({}) }));

it('refreshes the dashboard and the candidate after a decision (#288)', async () => {
  const { queryClient } = renderWithProviders(<OfferDecisionModal candidateId={42} offer={{ id: 7 } as Offer} show onHide={vi.fn()} />);
  const stale = watchKeys(queryClient, {
    kpis: queryKeys.dashboard.kpis, offers: queryKeys.dashboard.offerMetrics, candidate: queryKeys.candidates.detail(42), other: queryKeys.candidates.detail(43),
  });
  await userEvent.click(screen.getByRole('button', { name: /confirm|save|record/i }));
  await waitFor(() => expect(stale()).toEqual(['kpis', 'offers', 'candidate']));
});
