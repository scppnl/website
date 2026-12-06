import { appendFileSync } from 'node:fs';
import { projectsWithTarget } from './nx-projects.mjs';
import { isMain, main, nx } from './process.mjs';

export function selectedContainers(projects) {
  return projectsWithTarget(projects, 'docker');
}

export function writeContainerSelection(projects, output = process.env.GITHUB_OUTPUT) {
  const containers = selectedContainers(projects);
  if (output) appendFileSync(output, `containers=${JSON.stringify(containers)}\n`);
}

if (isMain(import.meta.url)) main(() => {
  const projects = JSON.parse(process.env.CONTAINERS ?? 'null');
  if (!Array.isArray(projects) || projects.some(name => typeof name !== 'string'
    || !/^[a-zA-Z0-9][a-zA-Z0-9._/-]*$/.test(name))) {
    throw new Error('Expected CONTAINERS to be a JSON array of Nx project names');
  }
  // One at a time: every API publish builds src/shared/api-hosting into the same obj and bin
  // folders, so concurrent publishes collide (MSB3026).
  if (projects.length) nx(['run-many', '--target=docker', `--projects=${projects.join(',')}`,
    '--parallel=1', '--outputStyle=static']);
});
