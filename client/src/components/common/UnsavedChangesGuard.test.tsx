import { beforeEach, describe, expect, it } from 'vitest';
import { act, fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { createMemoryRouter, Link, RouterProvider } from 'react-router-dom';
import { endSession } from '@/services/session';
import UnsavedChangesGuard from './UnsavedChangesGuard';
import { useAskBeforeLeaving } from './useAskBeforeLeaving';

function Form() {
  const [text, setText] = useState('');
  return (
    <>
      <input aria-label="Text" value={text} onChange={(e) => setText(e.target.value)} />
      <button onClick={() => setTimeout(() => setText(''), 0)}>Save soon</button>
      <Link to="/other">Other page</Link>
      <Link to="/form?tab=2">Same page</Link>
      <UnsavedChangesGuard when={text !== ''} message="Not saved." />
    </>
  );
}
function Page() {
  const [shown, setShown] = useState(true);
  const { ask, question } = useAskBeforeLeaving();
  return (
    <>
      {question}
      <button onClick={() => ask(() => setShown(false))}>Another tab</button>
      {shown ? <Form /> : <p>Form gone</p>}
    </>
  );
}

describe('UnsavedChangesGuard (#292)', () => {
  let router: ReturnType<typeof createMemoryRouter>;
  const type = () => userEvent.type(screen.getByLabelText('Text'), 'x');
  const question = () => screen.queryByRole('dialog', { name: 'Leave without saving?' });
  const closeTab = () => {
    const event = new Event('beforeunload', { cancelable: true });
    window.dispatchEvent(event);
    return event.defaultPrevented ? 'asked' : 'closed';
  };
  beforeEach(() => {
    router = createMemoryRouter([{ path: '/form', element: <Page /> }, { path: '*', element: <p>Elsewhere</p> }], { initialEntries: ['/before', '/form'], initialIndex: 1 });
    render(<RouterProvider router={router} />);
  });

  it('stays out of the way while there is nothing to lose', async () => {
    expect(closeTab()).toBe('closed');
    await userEvent.click(screen.getByText('Other page'));
    expect(screen.getByText('Elsewhere')).toBeInTheDocument();
  });

  it.each([
    ['a link', () => userEvent.click(screen.getByText('Other page'))],
    ['the back button', () => act(() => router.navigate(-1))],
  ])('asks on %s, and can stay or leave', async (_name, leave) => {
    await type();
    await leave();
    expect(question()).toHaveTextContent('Not saved.');
    await userEvent.click(screen.getByRole('button', { name: 'Stay' }));
    expect(question()).not.toBeInTheDocument();
    expect(screen.getByLabelText('Text')).toHaveValue('x');

    await leave();
    await userEvent.click(screen.getByRole('button', { name: 'Leave' }));
    expect(screen.getByText('Elsewhere')).toBeInTheDocument();
    expect(closeTab()).toBe('closed');
  });

  it('does not ask when only the address of the same page changes', async () => {
    await type();
    await userEvent.click(screen.getByText('Same page'));
    expect(question()).not.toBeInTheDocument();
    expect(router.state.location.search).toBe('?tab=2');
  });

  it('asks when the tab is closed, but not once the session has ended', async () => {
    await type();
    expect(closeTab()).toBe('asked');
    act(() => endSession());
    expect(closeTab()).toBe('closed');
  });

  it('leaves by itself when the work is saved while the question is open', async () => {
    await type();
    await userEvent.click(screen.getByText('Other page'));
    expect(question()).toBeInTheDocument();
    fireEvent.click(screen.getByText('Save soon'));
    expect(await screen.findByText('Elsewhere')).toBeInTheDocument();
  });

  it('asks for a control that hides the form without a change of page', async () => {
    await type();
    await userEvent.click(screen.getByText('Another tab'));
    expect(question()).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Leave' }));
    expect(screen.getByText('Form gone')).toBeInTheDocument();
  });
});
