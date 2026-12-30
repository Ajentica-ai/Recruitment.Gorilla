import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Bell } from 'lucide-react';

import { Button } from '@/components/ui/button';
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuGroup,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu';
import { getNotifications, markAllNotificationsRead, markNotificationRead } from '@/services/api';
import { cn } from '@/lib/utils';
import { useOptionalAuth } from '../auth/AuthContext';
import { useReadOnly } from '@/maintenance/readOnly';
import type { AppNotification } from '@/types';
import { queryKeys } from '@/queryKeys';

const relativeTime = (iso: string): string => {
  const mins = Math.round((Date.now() - new Date(iso).getTime()) / 60000);
  if (mins < 1) return 'just now';
  if (mins < 60) return `${mins}m ago`;
  const hours = Math.round(mins / 60);
  if (hours < 24) return `${hours}h ago`;
  const days = Math.round(hours / 24);
  if (days < 30) return `${days}d ago`;
  return new Date(iso).toLocaleDateString();
};

/** Text in the menu that is there to be read, not chosen. */
const NOTE = 'text-[length:var(--text-sm)] font-normal text-muted-foreground data-[disabled]:opacity-100';

/** Topbar notification bell: unread dot + a panel of recent notifications. */
export default function NotificationBell() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);
  const readOnly = useReadOnly();
  // The API refuses everything but change-password while a temporary password is pending (#264), so do not ask.
  const mustChangePassword = useOptionalAuth()?.mustChangePassword ?? false;

  const { data, isLoadingError, refetch } = useQuery({
    queryKey: queryKeys.notifications,
    queryFn: getNotifications,
    refetchInterval: 60_000,
    enabled: !mustChangePassword,
  });

  const items = data?.items ?? [];
  const unread = data?.unreadCount ?? 0;

  const readOne = useMutation({
    mutationFn: (id: number) => markNotificationRead(id),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: queryKeys.notifications }),
  });
  const readAll = useMutation({
    mutationFn: () => markAllNotificationsRead(),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: queryKeys.notifications }),
  });

  const openItem = (n: AppNotification) => {
    setOpen(false);
    if (!n.isRead && !readOnly) readOne.mutate(n.id);
    if (n.linkUrl) navigate(n.linkUrl);
  };

  return (
    <DropdownMenu open={open} onOpenChange={setOpen}>
      <DropdownMenuTrigger asChild>
        <Button
          variant="ghost"
          size="iconSm"
          className="relative"
          aria-label={unread > 0 ? `Notifications, ${unread} unread` : 'Notifications'}
        >
          <Bell strokeWidth={1.75} aria-hidden="true" />
          {/* A count, not a number in a red circle: the count IS the
              information, and the ring matches the rail behind it so the badge
              reads as sitting on the bell rather than floating over it. */}
          {unread > 0 && (
            <span
              className={cn(
                'absolute -top-0.5 -right-0.5 grid min-w-4 place-items-center rounded-full px-1',
                'bg-destructive text-[10px] leading-4 font-bold text-white',
                'ring-2 ring-rail',
              )}
              aria-hidden="true"
            >
              {unread > 9 ? '9+' : unread}
            </span>
          )}
        </Button>
      </DropdownMenuTrigger>

      {/* Radix menus skip anything that is not a menu item when the arrow keys move, so everything here is one (#289). */}
      <DropdownMenuContent align="end" className="w-80 p-0">
        <div className="flex items-center justify-between gap-2 border-b border-line px-4 py-2">
          <span className="text-[length:var(--text-md)] font-semibold">Notifications</span>
          {unread > 0 && (
            <DropdownMenuItem
              disabled={readOnly}
              className="cursor-pointer px-1.5 py-0.5 text-[length:var(--text-sm)] font-semibold text-[var(--primary-hover)] focus:text-accent-foreground"
              onSelect={(e) => {
                e.preventDefault(); // The panel stays open to show the result.
                if (!readAll.isPending) readAll.mutate();
              }}
            >
              Mark all read
            </DropdownMenuItem>
          )}
        </div>

        {isLoadingError ? (
          <div className="flex flex-col items-center gap-1 px-4 py-4">
            <DropdownMenuItem disabled className={NOTE}>
              Couldn't load your notifications.
            </DropdownMenuItem>
            <DropdownMenuItem
              className="cursor-pointer border border-border"
              onSelect={(e) => {
                e.preventDefault();
                void refetch();
              }}
            >
              Try again
            </DropdownMenuItem>
          </div>
        ) : items.length === 0 ? (
          <DropdownMenuItem disabled className={cn(NOTE, 'justify-center px-4 py-6')}>
            No notifications.
          </DropdownMenuItem>
        ) : (
          <DropdownMenuGroup className="max-h-80 overflow-y-auto p-1">
            {items.map((n) => (
              <DropdownMenuItem
                key={n.id}
                textValue={n.title}
                className={cn(
                  'w-full cursor-pointer flex-col items-stretch gap-0.5 py-2 text-left',
                  // Unread is carried by weight and a dot, not by a tinted
                  // row: a list where half the rows are tinted reads as a
                  // selection, not as a read state.
                  n.isRead && 'font-normal',
                )}
                onSelect={() => openItem(n)}
              >
                <span className="flex items-center gap-2">
                  {!n.isRead && (
                    <span className="size-1.5 shrink-0 rounded-full bg-brand" aria-hidden="true" />
                  )}
                  <span className="min-w-0 flex-1 truncate text-[length:var(--text-md)] text-foreground">
                    {!n.isRead && <span className="sr-only">Unread: </span>}
                    {n.title}
                  </span>
                  <span className="shrink-0 text-[length:var(--text-2xs)] text-muted-foreground">
                    {relativeTime(n.createdAt)}
                  </span>
                </span>
                <span
                  className={cn(
                    'text-[length:var(--text-sm)] font-normal text-muted-foreground',
                    !n.isRead && 'ps-3.5',
                  )}
                >
                  {n.message}
                </span>
              </DropdownMenuItem>
            ))}
          </DropdownMenuGroup>
        )}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
