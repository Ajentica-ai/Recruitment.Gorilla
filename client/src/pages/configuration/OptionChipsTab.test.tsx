import { expect, it, vi } from 'vitest';
import { act, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useQueryClient, type QueryClient } from '@tanstack/react-query';
import { renderWithProviders } from '../../test/renderWithProviders';
import OptionChipsTab, { type OptionApi } from './OptionChipsTab';

const skill = { id: 1, name: 'React', sortOrder: 1, isActive: true };

it('shows a failed load as a failure, holds adding back, and keeps a loaded list when a refresh fails (#287)', async () => {
  const list = vi.fn<OptionApi['list']>().mockRejectedValueOnce(new Error('500')).mockResolvedValueOnce([skill]);
  let client!: QueryClient;
  const Tab = () => {
    client = useQueryClient();
    return (
      <OptionChipsTab
        noun="skill" queryKey="skills" addPlaceholder="Add" description="Skills"
        api={{ list, create: vi.fn(), update: vi.fn(), remove: vi.fn() }}
      />
    );
  };
  renderWithProviders(<Tab />);

  expect(await screen.findByRole('alert')).toHaveTextContent("Couldn't load the skills");
  expect(screen.queryByText('No skill values yet')).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Add skill' })).not.toBeInTheDocument();

  await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
  expect(await screen.findByRole('button', { name: 'Edit React' })).toBeInTheDocument();

  list.mockRejectedValue(new Error('500'));
  await act(async () => { await client.refetchQueries(); });
  expect(screen.getByRole('button', { name: 'Edit React' })).toBeInTheDocument();
});
