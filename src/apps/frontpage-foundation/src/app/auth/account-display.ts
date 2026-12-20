import { AuthSession } from './auth-session';

function nameWords(session: AuthSession): string[] {
  return (session.name ?? '').split(/\s+/).filter(Boolean);
}

export function accountFullName(session: AuthSession): string {
  return nameWords(session).join(' ') || session.email;
}

export function accountShortName(session: AuthSession): string {
  return nameWords(session)[0] ?? session.email.split('@')[0];
}

export function accountInitials(session: AuthSession): string {
  const words = nameWords(session);
  const letters =
    words.length > 1
      ? [words[0], words[words.length - 1]].map((word) => [...word][0]).join('')
      : [...(words[0] ?? session.email)][0];
  return letters.toLocaleUpperCase('nl');
}
