/** The longest value each candidate field can hold. The server has the same numbers in CandidateFieldLimits.cs (#269). */
export const FIELD_LIMITS = {
  fullName: 100,
  email: 200,
  phone: 50,
  currentTitle: 200,
  relevantExperience: 100,
  location: 200,
  sourceDetail: 300,
  url: 500,
  /** Degree, institution, job title and company. */
  rowText: 200,
  /** Graduation year and CGPA. */
  shortText: 50,
  duration: 100,
} as const;
