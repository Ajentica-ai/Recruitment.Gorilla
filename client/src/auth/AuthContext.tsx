import {
  createContext,
  useContext,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ReactNode,
} from 'react';
import { forgetSession, login as apiLogin, logout as apiLogout, refreshSession } from '../services/api';
import { endSession, onOtherTab, onSessionExpired, tellOtherTabs } from '../services/session';
import type { AuthUser, LoginPayload, LoginResult, Role } from '../types';

interface AuthContextValue {
  isAuthenticated: boolean;
  user: AuthUser | null;
  loading: boolean;
  login: (payload: LoginPayload) => Promise<AuthUser>;
  logout: () => Promise<void>;
  /** Re-sync auth state from the latest token (e.g. after changing password). */
  refresh: () => Promise<void>;
  hasRole: (role: Role) => boolean;
  hasAnyRole: (...roles: Role[]) => boolean;
  isSuperAdmin: boolean;
  isAdminOrAbove: boolean;
  canWriteCandidates: boolean;
  /** Bottom of the hierarchy: holds no SuperAdmin/Admin/Recruiter role (dashboard + assigned interviews only). */
  isInterviewerOnly: boolean;
  mustChangePassword: boolean;
  /**
   * True once the user has chosen to log out, until the next sign-in. Lets the route guard tell
   * that apart from an expired session: only the latter should remember the page to return to.
   */
  loggedOut: boolean;
  /** True when the session ended by itself while the user was working, until the next sign-in (#291). */
  expired: boolean;
}

// Exported so a test can supply auth state directly, without standing up AuthProvider (which
// refreshes the session over the network on mount).
// eslint-disable-next-line react-refresh/only-export-components
export const AuthContext = createContext<AuthContextValue | undefined>(undefined);

function toUser(res: LoginResult): AuthUser {
  return {
    id: res.userId,
    name: res.name,
    email: res.email,
    roles: res.roles,
    mustChangePassword: res.mustChangePassword,
  };
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<AuthUser | null>(null);
  const [loading, setLoading] = useState(true);
  const [loggedOut, setLoggedOut] = useState(false);
  const [expired, setExpired] = useState(false);

  // On first load, try to restore a session from the httpOnly refresh cookie.
  useEffect(() => {
    let mounted = true;
    refreshSession()
      .then((res) => {
        if (mounted && res) setUser(toUser(res));
      })
      .finally(() => {
        if (mounted) setLoading(false);
      });
    return () => {
      mounted = false;
    };
  }, []);

  // Signed out, or the session could not be renewed. An effect, so the pages reading the cache are gone first; clearing it
  // under them would make them ask again (#281).
  const signedInId = user?.id ?? null;
  const previousId = useRef<number | null>(null);
  useEffect(() => {
    if (signedInId === null && previousId.current !== null) endSession();
    previousId.current = signedInId;
  }, [signedInId]);

  useEffect(
    () =>
      onSessionExpired(() => {
        setExpired(true);
        setUser(null);
      }),
    [],
  );

  // All tabs share one session, so follow what another one did instead of finding out at the next request (#284).
  useEffect(
    () =>
      onOtherTab((news) => {
        if (news.type === 'signed-in' && news.userId === signedInId) return;
        forgetSession();
        setLoggedOut(true); // Whoever comes next starts on their own first page, not on this one.
        setUser(null);
        if (news.type === 'signed-out') return;
        if (signedInId !== null) {
          // Someone else. Load the app again: work still running here, such as an upload, must not go on in their name.
          endSession();
          window.location.assign(import.meta.env.BASE_URL);
          return;
        }
        void refreshSession().then((res) => {
          if (!res) return;
          endSession(); // As in login: before the new user's pages open and start asking.
          setLoggedOut(false);
          setExpired(false);
          setUser(toUser(res));
        });
      }),
    [signedInId],
  );

  const value = useMemo<AuthContextValue>(() => {
    const roles = user?.roles ?? [];
    const hasRole = (role: Role) => roles.includes(role);
    const hasAnyRole = (...want: Role[]) => want.some((r) => roles.includes(r));
    return {
      isAuthenticated: user !== null,
      user,
      loading,
      login: async (payload) => {
        const res = await apiLogin(payload);
        const u = toUser(res);
        endSession(); // Whatever is left belongs to someone else. Before the new user's pages open and start asking.
        setLoggedOut(false);
        setExpired(false);
        setUser(u);
        tellOtherTabs({ type: 'signed-in', userId: u.id });
        return u;
      },
      logout: async () => {
        setLoggedOut(true);
        try {
          await apiLogout();
        } catch (err) {
          setLoggedOut(false);
          throw err;
        }
        setUser(null);
        tellOtherTabs({ type: 'signed-out' });
      },
      refresh: async () => {
        const res = await refreshSession();
        if (res && user && res.userId !== user.id) endSession();
        setUser(res ? toUser(res) : null);
      },
      hasRole,
      hasAnyRole,
      isSuperAdmin: hasRole('SuperAdmin'),
      isAdminOrAbove: hasAnyRole('SuperAdmin', 'Admin'),
      canWriteCandidates: hasAnyRole('SuperAdmin', 'Admin', 'Recruiter'),
      isInterviewerOnly: user !== null && !hasAnyRole('SuperAdmin', 'Admin', 'Recruiter'),
      mustChangePassword: user?.mustChangePassword ?? false,
      loggedOut,
      expired,
    };
  }, [user, loading, loggedOut, expired]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

// eslint-disable-next-line react-refresh/only-export-components
export function useAuth(): AuthContextValue {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used within AuthProvider');
  return ctx;
}

/**
 * Auth state when there is a provider, `undefined` when there is not.
 *
 * For leaf components that only *adjust* themselves by role and must still render without one,
 * so they can be exercised in isolation. Anything that cannot work without a signed-in user
 * should keep using `useAuth` and fail loudly instead.
 */
// eslint-disable-next-line react-refresh/only-export-components
export function useOptionalAuth(): AuthContextValue | undefined {
  return useContext(AuthContext);
}
