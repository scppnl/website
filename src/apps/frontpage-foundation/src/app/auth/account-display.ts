import { AuthSession } from './auth-session';

/** Words of the display name, or of nothing when Google sent no name. */
function nameWords(session: AuthSession): string[] {
  return (session.name ?? '').split(/\s+/).filter(Boolean);
}

/** What to call the user in full: the name when there is one, else the e-mail address. */
export function accountFullName(session: AuthSession): string {
  return nameWords(session).join(' ') || session.email;
}

/** A short label for a button: the first name, else the part of the e-mail address before the @. */
export function accountShortName(session: AuthSession): string {
  return nameWords(session)[0] ?? session.email.split('@')[0];
}

/** One or two capitals for an avatar: first and last name, else the first letter of the e-mail address. */
export function accountInitials(session: AuthSession): string {
  const words = nameWords(session);
  const letters =
    words.length > 1
      ? [words[0], words[words.length - 1]].map((word) => [...word][0]).join('')
      : [...(words[0] ?? session.email)][0];
  return letters.toLocaleUpperCase('nl');
}
