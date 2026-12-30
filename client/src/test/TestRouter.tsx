import { createContext, useContext, useState, type ReactNode } from 'react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';

const Shown = createContext<ReactNode>(null);
const ShowIt = () => useContext(Shown);

/** A data router, as in the app: `useBlocker` works in no other (#292). Every path shows `children`. */
export default function TestRouter({ children }: { children: ReactNode }) {
  const [router] = useState(() => createMemoryRouter([{ path: '*', element: <ShowIt /> }]));
  return (
    <Shown.Provider value={children}>
      <RouterProvider router={router} />
    </Shown.Provider>
  );
}
