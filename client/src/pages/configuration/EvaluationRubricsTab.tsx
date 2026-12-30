import { useMemo, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Copy,
  FileCheck2,
  Pencil,
  Plus,
  Star,
  Trash2,
} from 'lucide-react';
import {
  cloneEvaluationRubric,
  deleteEvaluationRubric,
  getEvaluationRubrics,
  setDefaultEvaluationRubric,
} from '../../services/api';
import ConfirmModal from '../../components/common/ConfirmModal';
import EmptyState from '../../components/common/EmptyState';
import { SkeletonRows } from '../../components/common/Loading';
import { Button } from '@/components/ui/button';
import { Badge } from '@/components/ui/badge';
import { SearchInput } from '@/components/ui/search-input';
import type { EvaluationRubric } from '../../types';
import RubricEditor from './RubricEditor';
import { queryKeys } from '@/queryKeys';

const STATUS_FILTERS: { id: 'all' | 'active' | 'inactive' | 'default'; label: string }[] = [
  { id: 'all', label: 'All' },
  { id: 'active', label: 'Active' },
  { id: 'inactive', label: 'Inactive' },
  { id: 'default', label: 'Default' },
];

export default function EvaluationRubricsTab() {
  const queryClient = useQueryClient();

  const { data: rubrics = [], isLoading, isError } = useQuery({
    queryKey: queryKeys.evaluations.rubrics,
    queryFn: getEvaluationRubrics,
  });

  // Filter & Search states
  const [query, setQuery] = useState('');
  const [statusFilter, setStatusFilter] = useState<'all' | 'active' | 'inactive' | 'default'>('all');

  const filteredRubrics = useMemo(() => {
    const q = query.trim().toLowerCase();
    return rubrics.filter((r) => {
      if (statusFilter === 'active' && !r.isActive) return false;
      if (statusFilter === 'inactive' && r.isActive) return false;
      if (statusFilter === 'default' && !r.isDefault) return false;
      if (!q) return true;
      return (
        r.name.toLowerCase().includes(q) ||
        (r.description && r.description.toLowerCase().includes(q))
      );
    });
  }, [rubrics, query, statusFilter]);

  // The rubric being edited; 'new' for a new one, null when the editor is closed.
  const [editing, setEditing] = useState<EvaluationRubric | 'new' | null>(null);

  // Delete modal state
  const [deleteTarget, setDeleteTarget] = useState<EvaluationRubric | null>(null);

  // Mutations
  const deleteMutation = useMutation({
    mutationFn: (id: number) => deleteEvaluationRubric(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.evaluations.rubrics });
      setDeleteTarget(null);
    },
  });

  const cloneMutation = useMutation({
    mutationFn: (id: number) => cloneEvaluationRubric(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.evaluations.rubrics });
    },
  });

  const setDefaultMutation = useMutation({
    mutationFn: (id: number) => setDefaultEvaluationRubric(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: queryKeys.evaluations.rubrics });
    },
  });

  return (
    <div className="evaluation-rubrics-tab page-stack">
      {/* Search and Action Toolbar */}
      <div className="data-toolbar">
        <SearchInput
          wrapperClassName="data-toolbar__search"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          placeholder="Search rubric name or description…"
          aria-label="Search evaluation rubrics"
        />
        <div className="data-toolbar__end">
          <div className="segmented" role="group" aria-label="Filter rubrics by status">
            {STATUS_FILTERS.map((f) => (
              <button
                key={f.id}
                type="button"
                aria-pressed={statusFilter === f.id}
                className={statusFilter === f.id ? 'active' : ''}
                onClick={() => setStatusFilter(f.id)}
              >
                {f.label}
              </button>
            ))}
          </div>
          <div className="toolbar-divider hidden sm:block" />
          <Button write size="sm" onClick={() => setEditing('new')} className="shrink-0 gap-1.5">
            <Plus size={15} strokeWidth={2} aria-hidden="true" />
            <span>Add rubric scorecard</span>
          </Button>
        </div>
      </div>

      {isLoading ? (
        <SkeletonRows rows={5} label="Loading evaluation rubrics" />
      ) : isError ? (
        <EmptyState
          variant="error"
          title="Could not load evaluation rubrics"
          description="The request failed. Please refresh the page to try again."
        />
      ) : rubrics.length === 0 ? (
        <EmptyState
          icon={<FileCheck2 size={24} strokeWidth={1.5} />}
          title="No evaluation rubrics yet"
          description="Create custom rubric scorecards to evaluate candidates with role-specific criteria."
          action={
            <Button write onClick={() => setEditing('new')}>
              Create your first rubric
            </Button>
          }
        />
      ) : filteredRubrics.length === 0 ? (
        <EmptyState
          icon={<FileCheck2 size={24} strokeWidth={1.5} />}
          title="No rubrics match these filters"
          description="Try a different search query or status filter."
          action={
            <Button
              variant="outline"
              onClick={() => {
                setQuery('');
                setStatusFilter('all');
              }}
            >
              Clear filters
            </Button>
          }
        />
      ) : (
        <div className="table-wrap">
          <table className="table table-cards align-middle">
            <thead>
              <tr>
                <th className="w-[360px] lg:w-[420px]">Rubric Name</th>
                <th>Description</th>
                <th className="w-28 text-center">Criteria</th>
                <th className="w-36 text-center">Assigned Openings</th>
                <th className="w-24 text-center">Status</th>
                <th className="w-28 text-right">Actions</th>
              </tr>
            </thead>
            <tbody>
              {filteredRubrics.map((r) => (
                <tr key={r.id}>
                  <td>
                    <div className="flex items-center gap-2">
                      <span className="font-semibold">{r.name}</span>
                      {r.isDefault && (
                        <Badge variant="brand">
                          <Star fill="currentColor" />
                          Default
                        </Badge>
                      )}
                    </div>
                  </td>
                  <td>
                    <span className="text-muted-foreground text-[length:var(--text-sm)] line-clamp-2">
                      {r.description || '—'}
                    </span>
                  </td>
                  <td className="text-center">
                    <Badge variant="neutral">{r.criteriaCount} in {r.domains.length} {r.domains.length === 1 ? 'domain' : 'domains'}</Badge>
                  </td>
                  <td className="text-center">
                    <Badge variant="info">
                      {r.assignedRolesCount} {r.assignedRolesCount === 1 ? 'opening' : 'openings'}
                    </Badge>
                  </td>
                  <td className="text-center">
                    {r.isActive ? (
                      <Badge variant="success">Active</Badge>
                    ) : (
                      <Badge variant="neutral">Inactive</Badge>
                    )}
                  </td>
                  <td>
                    <div className="flex items-center justify-end gap-1">
                      <Button
                        variant="ghost"
                        size="sm"
                        className="btn-icon"
                        title="Edit rubric"
                        aria-label={`Edit ${r.name}`}
                        onClick={() => setEditing(r)}
                      >
                        <Pencil size={14} />
                      </Button>
                      <Button write
                        variant="ghost"
                        size="sm"
                        className="btn-icon"
                        title="Duplicate rubric"
                        aria-label={`Duplicate ${r.name}`}
                        onClick={() => cloneMutation.mutate(r.id)}
                        disabled={cloneMutation.isPending}
                      >
                        <Copy size={14} />
                      </Button>
                      {!r.isDefault && (
                        <Button write
                          variant="ghost"
                          size="sm"
                          className="btn-icon text-warning-foreground"
                          title="Set as system default"
                          aria-label={`Set ${r.name} as default`}
                          onClick={() => setDefaultMutation.mutate(r.id)}
                          disabled={setDefaultMutation.isPending}
                        >
                          <Star size={14} />
                        </Button>
                      )}
                      {!r.isDefault && (
                        <Button write
                          variant="ghost"
                          size="sm"
                          className="btn-icon text-[var(--danger-text)]"
                          title="Delete rubric"
                          aria-label={`Delete ${r.name}`}
                          onClick={() => setDeleteTarget(r)}
                        >
                          <Trash2 size={14} />
                        </Button>
                      )}
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {editing && (
        <RubricEditor
          rubric={editing === 'new' ? null : editing}
          makeDefault={rubrics.length === 0}
          onClose={() => setEditing(null)}
        />
      )}

      {/* Delete Confirmation Modal */}
      {deleteTarget && (
        <ConfirmModal
          show={!!deleteTarget}
          title={`Delete Rubric: ${deleteTarget.name}?`}
          confirmLabel="Delete Rubric"
          confirmVariant="destructive"
          onConfirm={() => deleteMutation.mutate(deleteTarget.id)}
          onCancel={() => setDeleteTarget(null)}
          pending={deleteMutation.isPending}
        >
          Are you sure you want to delete &ldquo;{deleteTarget.name}&rdquo;? Job openings linked to this rubric will automatically revert to the system default.
        </ConfirmModal>
      )}
    </div>
  );
}
