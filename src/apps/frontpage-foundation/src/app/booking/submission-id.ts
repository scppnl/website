export function newSubmissionId(): string {
  return crypto.randomUUID().toLowerCase();
}
