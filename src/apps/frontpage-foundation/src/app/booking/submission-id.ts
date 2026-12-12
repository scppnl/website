/** A fresh lowercase UUID, the form the booking API accepts as a `submissionId`. */
export function newSubmissionId(): string {
  return crypto.randomUUID().toLowerCase();
}
