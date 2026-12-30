import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { getHrDirectorySettings, saveHrDirectorySettings, testHrDirectory } from '../../services/api';
import type { HrDirectorySettings } from '../../types';
import { useToast } from '../../components/ToastStack';
import SectionCard from '../../components/common/SectionCard';
import EmptyState from '../../components/common/EmptyState';
import PasswordInput from '../../components/common/PasswordInput';
import { SkeletonRows } from '../../components/common/Loading';
import { serverErrorMessage } from '@/lib/evaluationShares';
import { Alert, AlertDescription } from '@/components/ui/alert';
import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { CheckboxField, Field, FieldStack } from '@/components/ui/field';
import { Input } from '@/components/ui/input';
import { queryKeys } from '@/queryKeys';

const QUERY_KEY = queryKeys.config.hrDirectory;

/** The connection to the GorillaHR employee directory behind the referrer lookup (#157). Super Admin only. */
export default function HrDirectorySettingsTab() {
  const { data, isError, refetch } = useQuery({ queryKey: QUERY_KEY, queryFn: getHrDirectorySettings });
  if (isError)
    return (
      <EmptyState
        variant="error"
        title="Couldn't load the employee directory settings"
        action={<Button variant="outline" onClick={() => void refetch()}>Try again</Button>}
      />
    );
  if (!data) return <SkeletonRows rows={4} label="Loading employee directory settings" />;
  return <SettingsForm settings={data} />;
}

function SettingsForm({ settings }: { settings: HrDirectorySettings }) {
  const { addToast } = useToast();
  const queryClient = useQueryClient();
  const [baseUrl, setBaseUrl] = useState(settings.baseUrl);
  const [apiKey, setApiKey] = useState('');
  const [enabled, setEnabled] = useState(settings.enabled);
  const [error, setError] = useState('');

  const save = useMutation({
    mutationFn: () => saveHrDirectorySettings({ enabled, baseUrl: baseUrl.trim() || null, apiKey: apiKey.trim() || null }),
    onSuccess: (fresh) => {
      queryClient.setQueryData(QUERY_KEY, fresh);
      void queryClient.invalidateQueries({ queryKey: queryKeys.referrers.directory });
      setApiKey('');
      test.reset();
      addToast('Employee directory settings saved.');
    },
    onError: (err) => setError(serverErrorMessage(err, 'Could not save the settings.')),
  });
  const test = useMutation({ mutationFn: testHrDirectory });

  return (
    <SectionCard
      className="max-w-3xl"
      title="Employee directory"
      description="Lets recruiters pick the referring employee from GorillaHR instead of typing their details."
      actions={<Badge variant={settings.enabled ? 'success' : 'neutral'}>{settings.enabled ? 'On' : 'Off'}</Badge>}
    >
      <form
        onSubmit={(e) => {
          e.preventDefault();
          setError('');
          save.mutate();
        }}
      >
        <FieldStack>
          {settings.configFallback && (
            <Alert variant="info">
              <AlertDescription>Using the server's configuration file. Saving here replaces it.</AlertDescription>
            </Alert>
          )}
          <CheckboxField
            id="hr-directory-enabled"
            label="Use the employee directory"
            description="While it is off or unreachable, recruiters type the referrer's details. Saving a candidate never depends on it."
            checked={enabled}
            onCheckedChange={setEnabled}
          />
          <Field label="Directory address" help="The https address GorillaHR gave you, without /v1.">
            {(p) => <Input {...p} type="url" maxLength={500} placeholder="https://" value={baseUrl} onChange={(e) => setBaseUrl(e.target.value)} />}
          </Field>
          <Field label="API key" help={settings.apiKeySet ? 'A key is stored. Leave blank to keep it.' : 'The key needs the directory:read scope.'}>
            {(p) => (
              <PasswordInput {...p} autoComplete="new-password" value={apiKey} onChange={(e) => setApiKey(e.target.value)} />
            )}
          </Field>
          {error && <p role="alert" className="text-[length:var(--text-sm)] text-[var(--danger-text)]">{error}</p>}
          <div className="flex flex-wrap items-center gap-2">
            <Button write type="submit" disabled={save.isPending}>{save.isPending ? 'Saving…' : 'Save settings'}</Button>
            <Button write type="button" variant="outline" disabled={test.isPending} onClick={() => test.mutate()}>
              {test.isPending ? 'Testing…' : 'Test saved connection'}
            </Button>
          </div>
          {(test.data || test.isError) && (
            <Alert variant={test.data?.ok ? 'success' : 'danger'}>
              <AlertDescription role="status">
                {test.data?.ok ? 'The directory answered.' : (test.data?.error ?? 'The test could not be run.')}
              </AlertDescription>
            </Alert>
          )}
        </FieldStack>
      </form>
    </SectionCard>
  );
}
