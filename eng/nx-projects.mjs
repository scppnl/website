import { nx } from './process.mjs';

// The selected Nx projects that define the given target, in their original order.
export function projectsWithTarget(projects, target) {
  return projects.filter((name) => {
    const project = JSON.parse(nx(['show', 'project', name, '--json'], {
      stdio: ['ignore', 'pipe', 'inherit'],
    }));
    return Boolean(project.targets?.[target]);
  });
}

// .NET projects are the ones with a restore target (see eng/dotnet.mjs). They share referenced
// projects such as src/shared/api-hosting, so concurrent builds or publishes write the same
// obj and bin folders and fail with MSB3026. Run them one at a time.
export function dotnetProjects(projects) {
  return projectsWithTarget(projects, 'restore');
}
