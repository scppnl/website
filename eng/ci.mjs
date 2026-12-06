import { appendFileSync } from 'node:fs';
import { install } from './install.mjs';
import { main, nx } from './process.mjs';
import { options, selectProjects } from './select-projects.mjs';
import { selectedSites, writeSelection } from './production.mjs';
import { writeGatewaySelection } from './gateway.mjs';
import { writeContainerSelection } from './containers.mjs';
import { dotnetProjects } from './nx-projects.mjs';
import { writeSelectionSummary } from './selection-summary.mjs';

main(async () => {
  const selection = await selectProjects(options());
  if (process.env.GITHUB_EVENT_NAME === 'workflow_dispatch' && process.env.CI_SITES_ONLY === 'true') {
    selection.projects = selectedSites(selection.projects);
    selection.imageProjects = [];
    selection.reason += '; websites-only dispatch';
  }
  console.log(JSON.stringify(selection, null, 2));
  if (!selection.projects.length) {
    console.log('No affected projects; application installation, builds, and tests skipped.');
    writeContainerSelection([]);
    writeSelection([]);
    writeGatewaySelection([]);
    return;
  }
  try {
    writeSelectionSummary(selection, selection.projects);
  } catch (error) {
    console.warn(`Could not summarize the project selection: ${error.message}`);
  }
  install(selection.projects);
  // The front-end projects are independent and run two at a time. The .NET projects share
  // referenced projects and run one at a time (see eng/nx-projects.mjs).
  const dotnet = dotnetProjects(selection.projects);
  const others = selection.projects.filter((name) => !dotnet.includes(name));
  for (const [names, parallel] of [[others, 2], [dotnet, 1]]) {
    if (names.length) nx(['run-many', '--targets=build,test', `--projects=${names.join(',')}`,
      `--parallel=${parallel}`, '--outputStyle=static']);
  }
  // Publish selection only after every selected project has passed its checks.
  writeContainerSelection(selection.imageProjects);
  writeSelection(selection.projects);
  writeGatewaySelection(selection.projects);
  // Lets a failed publication name the commit this run compared with.
  if (selection.base && process.env.GITHUB_OUTPUT) appendFileSync(process.env.GITHUB_OUTPUT, `baseline=${selection.base}\n`);
});
