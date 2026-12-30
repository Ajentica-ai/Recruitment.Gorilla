import {
  createInterviewTypeOption,
  createSkillOption,
  createSourceOption,
  deleteInterviewTypeOption,
  deleteSkillOption,
  deleteSourceOption,
  getInterviewTypeOptions,
  getSkillOptions,
  getSourceOptions,
  updateInterviewTypeOption,
  updateSkillOption,
  updateSourceOption,
} from '../services/api';
import { useAuth } from '../auth/AuthContext';
import Page from '../components/common/Page';
import Tabs, { TabPanel, type TabDef } from '../components/common/Tabs';
import { useTabs } from '../components/common/useTabs';
import JobOpeningsTab from './configuration/JobOpeningsTab';
import JobOpeningFieldsTab from './configuration/JobOpeningFieldsTab';
import OptionChipsTab, { type OptionApi } from './configuration/OptionChipsTab';
import EmailSettingsTab from './configuration/EmailSettingsTab';
import CandidateEmailsTab from './configuration/CandidateEmailsTab';
import EmailDeliveryTab from './configuration/EmailDeliveryTab';
import HrDirectorySettingsTab from './configuration/HrDirectorySettingsTab';
import MaintenanceTab from './configuration/MaintenanceTab';
import SlackSettingsTab from './configuration/SlackSettingsTab';
import EvaluationRubricsTab from './configuration/EvaluationRubricsTab';

const skillsApi: OptionApi = {
  list: getSkillOptions,
  create: createSkillOption,
  update: updateSkillOption,
  remove: deleteSkillOption,
};

const interviewTypesApi: OptionApi = {
  list: getInterviewTypeOptions,
  create: createInterviewTypeOption,
  update: updateInterviewTypeOption,
  remove: deleteInterviewTypeOption,
};

const sourcesApi: OptionApi = {
  list: getSourceOptions,
  create: createSourceOption,
  update: updateSourceOption,
  remove: deleteSourceOption,
};

/**
 * Configuration is several unrelated jobs, so it is a tab each rather than
 * stacked cards on one long scroll. The active tab lives in the query string,
 * so a refresh keeps your place and a section can be linked to.
 *
 * Email and Slack are Super Admin only; the tabs are absent for everyone else
 * rather than present-and-failing, matching how the sidebar handles role-gated routes.
 */
export default function ConfigurationPage() {
  const { isSuperAdmin } = useAuth();

  const tabs: TabDef[] = [
    { id: 'rubrics', label: 'Evaluation rubrics' },
    { id: 'skills', label: 'Skills' },
    { id: 'sources', label: 'Candidate sources' },
    { id: 'interview-types', label: 'Interview types' },
    { id: 'candidate-emails', label: 'Candidate emails' },
    ...(isSuperAdmin ? [{ id: 'email', label: 'Email' }] : []),
    ...(isSuperAdmin ? [{ id: 'email-delivery', label: 'Email delivery' }] : []),
    ...(isSuperAdmin ? [{ id: 'slack', label: 'Slack' }] : []),
    ...(isSuperAdmin ? [{ id: 'hr-directory', label: 'Employee directory' }] : []),
    { id: 'jobs', label: 'Job openings' },
    { id: 'job-fields', label: 'Job opening fields' },
    { id: 'maintenance', label: 'Maintenance' },
  ];

  const [active, setActive] = useTabs(tabs);

  return (
    <Page>
      <Tabs tabs={tabs} active={active} onChange={setActive} ariaLabel="Configuration sections" />

      {active === 'jobs' && (
        <TabPanel id="jobs">
          <JobOpeningsTab />
        </TabPanel>
      )}

      {active === 'job-fields' && (
        <TabPanel id="job-fields">
          <JobOpeningFieldsTab />
        </TabPanel>
      )}

      {active === 'rubrics' && (
        <TabPanel id="rubrics">
          <EvaluationRubricsTab />
        </TabPanel>
      )}

      {active === 'skills' && (
        <TabPanel id="skills">
          <OptionChipsTab
            noun="skill"
            queryKey="skills"
            api={skillsApi}
            addPlaceholder="Add a skill…"
            description="Skills candidates can be tagged with. These appear in the candidate form's skills picker and as coloured badges on profiles."
          />
        </TabPanel>
      )}

      {active === 'sources' && (
        <TabPanel id="sources">
          <OptionChipsTab
            noun="source"
            queryKey="sources"
            api={sourcesApi}
            addPlaceholder="Add a source…"
            description="Where candidates come from — referral, job board, agency and so on. Recorded on each candidate so you can compare which channels actually produce hires."
          />
        </TabPanel>
      )}

      {active === 'interview-types' && (
        <TabPanel id="interview-types">
          <OptionChipsTab
            noun="interview type"
            queryKey="interview-types"
            api={interviewTypesApi}
            addPlaceholder="Add a type…"
            description="Interview types used as tags when scheduling — shown on the interview page and the candidate timeline."
          />
        </TabPanel>
      )}

      {active === 'candidate-emails' && (
        <TabPanel id="candidate-emails">
          <CandidateEmailsTab />
        </TabPanel>
      )}

      {active === 'email' && isSuperAdmin && (
        <TabPanel id="email">
          <EmailSettingsTab />
        </TabPanel>
      )}

      {active === 'email-delivery' && isSuperAdmin && (
        <TabPanel id="email-delivery">
          <EmailDeliveryTab />
        </TabPanel>
      )}

      {active === 'slack' && isSuperAdmin && (
        <TabPanel id="slack">
          <SlackSettingsTab />
        </TabPanel>
      )}

      {active === 'hr-directory' && isSuperAdmin && (
        <TabPanel id="hr-directory">
          <HrDirectorySettingsTab />
        </TabPanel>
      )}

      {active === 'maintenance' && (
        <TabPanel id="maintenance">
          <MaintenanceTab />
        </TabPanel>
      )}
    </Page>
  );
}
