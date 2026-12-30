import { afterEach, expect, it, vi } from 'vitest';
import { lazy } from 'react';
import { render, screen } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import PageArea, { PageError } from './PageArea';

const open = (page: () => Promise<{ default: () => React.ReactNode }>) => {
  const Page = lazy(page);
  render(
    <RouterProvider
      router={createMemoryRouter([
        { element: <><nav>Menu</nav><PageArea /></>, errorElement: <PageError />, children: [{ path: '/', element: <Page /> }] },
      ])}
    />,
  );
};

afterEach(() => vi.restoreAllMocks());

it('holds the place while a page downloads, then shows it (#293)', async () => {
  let arrive!: () => void;
  open(() => new Promise((resolve) => { arrive = () => resolve({ default: () => <p>The page</p> }); }));
  expect(await screen.findByRole('status', { name: 'Loading page' })).toBeInTheDocument();
  arrive();
  expect(await screen.findByText('The page')).toBeInTheDocument();
});

it('offers a reload when the page cannot be downloaded, as after a deploy (#293)', async () => {
  vi.spyOn(console, 'error').mockImplementation(() => {});
  open(() => Promise.reject(new Error('Failed to fetch dynamically imported module')));
  expect(await screen.findByRole('alert')).toHaveTextContent("This page couldn't be shown");
  expect(screen.getByRole('button', { name: 'Reload' })).toBeInTheDocument();
});
