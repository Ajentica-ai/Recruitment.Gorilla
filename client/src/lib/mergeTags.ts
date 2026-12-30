/** Example values for previewing a candidate email template (#15). The real ones are filled in by the server. */
const EXAMPLES: Record<string, string> = {
  candidate_name: 'Nadia Karim',
  role_title: 'Senior Backend Engineer',
  recruiter_name: 'Rafi Ahmed',
  status: 'Code Review',
  task_details: 'Build a small REST API. You have three days: https://example.com/task',
  interview_datetime: 'Tuesday, 12 Jan 2027, 09:00 UTC',
  interview_duration: '45 minutes',
};

/** Fills merge tags with example values. An unknown tag stays visible, so the mistake shows before saving. */
export const fillTags = (text: string): string =>
  text.replace(/\{\{\s*([^{}]*?)\s*\}\}/g, (whole, tag: string) => EXAMPLES[tag] ?? whole);
