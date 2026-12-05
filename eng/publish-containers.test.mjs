import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { canPublish, checkVersions, publishContainers } from './publish-containers.mjs';
import { root } from './process.mjs';

const configDigest = `sha256:${'a'.repeat(64)}`;
const manifestDigest = `sha256:${'b'.repeat(64)}`;
const env = {
  GITHUB_REF: 'refs/heads/main', GITHUB_EVENT_NAME: 'push', GITHUB_SHA: 'c'.repeat(40),
  DOCKER_HUB_USER: 'scppnl', CONTAINERS: '["booking-api","contact-api"]',
};
const ok = stdout => ({ status: 0, stdout, stderr: '' });

function fixture(override = () => undefined) {
  const calls = [];
  const exec = (command, args) => {
    calls.push([command, ...args]);
    const result = override(command, args);
    if (result !== undefined) return result;
    if (command === 'dotnet') {
      assert.equal(args[0], 'msbuild');
      assert.ok(args.includes('-property:Configuration=Release'));
      assert.ok(args.includes('-getProperty:Version'));
      if (args[1].includes('Auth.Api.csproj')) return ok('0.0.1');
      return ok(args[1].includes('Booking.Api.csproj') ? '1.2.3' : '2.3.4-rc.1');
    }
    assert.equal(command, 'docker');
    if (args[0] === 'image') return ok(configDigest);
    if (args[0] === 'manifest' && !args.includes('--verbose')) {
      return { status: 1, stderr: `no such manifest: docker.io/${args.at(-1)}\n` };
    }
    if (args[0] === 'manifest') return ok(JSON.stringify({
      Descriptor: { digest: manifestDigest }, SchemaV2Manifest: { config: { digest: configDigest } },
    }));
    assert.ok(['tag', 'push'].includes(args[0]));
    return ok('');
  };
  return { exec, calls };
}

test('exports verified deployment digests on success, empty selection and partial publication failure', () => {
  const directory = mkdtempSync(join(tmpdir(), 'published-outputs-'));
  try {
    const cases = [
      { selection: '[]', expected: [] },
      { selection: '["contact-api"]', expected: [{ service: 'contact-api', digest: manifestDigest }] },
      { selection: env.CONTAINERS, expected: ['booking-api', 'contact-api'].map(service => ({ service, digest: manifestDigest })) },
      { selection: env.CONTAINERS, fail: 'push', expected: [{ service: 'booking-api', digest: manifestDigest }] },
      { selection: env.CONTAINERS, fail: 'manifest', expected: [{ service: 'booking-api', digest: manifestDigest }] },
      { selection: env.CONTAINERS, fail: 'image', expected: [] },
    ];
    for (const [index, entry] of cases.entries()) {
      const output = join(directory, String(index));
      const { exec } = fixture((command, args) => entry.fail && command === 'docker'
        && args[0] === entry.fail && args.at(-1).includes('contact-api')
        // Fail manifest verification, after the successful push, rather than preflight.
        && (entry.fail !== 'manifest' || args.includes('--verbose'))
        ? { status: 23, stderr: 'operation failed' } : undefined);
      const action = () => publishContainers({ ...env, CONTAINERS: entry.selection, GITHUB_OUTPUT: output }, exec);
      if (entry.fail) assert.throws(action, /failed/);
      else action();
      assert.equal(readFileSync(output, 'utf8'), `published=${JSON.stringify(entry.expected)}\n`);
    }
  } finally { rmSync(directory, { recursive: true, force: true }); }
});

test('publishes independent csproj versions from built images after checking the entire batch', () => {
  const { exec, calls } = fixture();
  assert.deepEqual(publishContainers(env, exec), [
    { reference: 'scppnl/booking-api:1.2.3', digest: manifestDigest },
    { reference: 'scppnl/contact-api:2.3.4-rc.1', digest: manifestDigest },
  ]);
  const checks = calls.filter(call => call[1] === 'manifest' && !call.includes('--verbose'));
  assert.equal(checks.length, 2);
  assert.ok(calls.indexOf(checks.at(-1)) < calls.findIndex(call => call[1] === 'tag'));
  assert.deepEqual(calls.filter(call => call[1] === 'tag'), [
    ['docker', 'tag', 'booking-api:ci', 'scppnl/booking-api:1.2.3'],
    ['docker', 'tag', 'contact-api:ci', 'scppnl/contact-api:2.3.4-rc.1'],
  ]);
  assert.deepEqual(calls.filter(call => call[1] === 'push'), [
    ['docker', 'push', '--platform', 'linux/amd64', 'scppnl/booking-api:1.2.3'],
    ['docker', 'push', '--platform', 'linux/amd64', 'scppnl/contact-api:2.3.4-rc.1'],
  ]);
  assert.ok(!calls.some(call => call.includes('build') || call.includes('latest')));
});

test('the auth API is registered and published under its own csproj version', () => {
  const { exec, calls } = fixture();
  assert.deepEqual(publishContainers({ ...env, CONTAINERS: '["auth-api"]' }, exec), [
    { reference: 'scppnl/auth-api:0.0.1', digest: manifestDigest },
  ]);
  assert.ok(calls.some(call => call[0] === 'dotnet'
    && call[2] === 'src/foundation/auth-api/src/Scpp.Foundation.Auth.Api/Scpp.Foundation.Auth.Api.csproj'));
  assert.deepEqual(calls.filter(call => call[1] === 'tag'), [['docker', 'tag', 'auth-api:ci', 'scppnl/auth-api:0.0.1']]);
});

test('an existing tag for any API blocks every push and requests a version bump', () => {
  for (const project of ['access-api', 'auth-api', 'booking-api', 'contact-api']) {
    const { exec, calls } = fixture((command, args) => command === 'docker'
      && args[0] === 'manifest' && args.at(-1).includes(project) ? ok('{}') : undefined);
    assert.throws(() => publishContainers({ ...env, CONTAINERS: '["access-api","auth-api","booking-api","contact-api"]' }, exec),
      /already exists.*Bump/);
    assert.ok(!calls.some(call => ['tag', 'push'].includes(call[1])));
  }
});

test('only an explicit missing manifest allows a push; registry and process failures fail closed', () => {
  for (const result of [
    { status: 1, stderr: 'unauthorized: authentication required' },
    { status: 1, stderr: 'denied: requested access to the resource is denied' },
    { status: 1, stderr: 'toomanyrequests: rate exceeded' },
    { status: 1, stderr: 'registry unavailable' },
    { status: 1, stderr: 'no such manifest: docker.io/scppnl/wrong:1.2.3' },
    { status: null, signal: 'SIGTERM', stderr: '' },
    { error: new Error('timed out') },
  ]) {
    const { exec, calls } = fixture((command, args) => command === 'docker' && args[0] === 'manifest' ? result : undefined);
    assert.throws(() => publishContainers(env, exec), /Cannot establish|timed out/);
    assert.ok(!calls.some(call => ['tag', 'push'].includes(call[1])));
  }
});

test('rejects invalid selection, credentials, commit and version before pushing; empty selection is a no-op', () => {
  const { exec, calls } = fixture();
  assert.deepEqual(publishContainers({ ...env, CONTAINERS: '[]' }, exec), []);
  assert.equal(calls.length, 0);
  for (const invalid of [
    { CONTAINERS: 'null' }, { CONTAINERS: '["other-api"]' }, { CONTAINERS: '[1]' },
    { DOCKER_HUB_USER: '' }, { DOCKER_HUB_USER: 'other' }, { GITHUB_SHA: '' },
  ]) assert.throws(() => publishContainers({ ...env, ...invalid }, exec));
  assert.equal(calls.length, 0);
  for (const version of ['', '1.2.3+metadata', 'bad/tag', 'bad\nvalue', '-1.2.3', 'a'.repeat(129)]) {
    const bad = fixture(command => command === 'dotnet' ? ok(version) : undefined);
    assert.throws(() => publishContainers(env, bad.exec), /Invalid Docker tag/);
    assert.ok(!bad.calls.some(call => call[1] === 'push'));
  }
});

test('version evaluation, missing local images, retagging and push failures propagate', () => {
  for (const operation of ['msbuild', 'image', 'tag', 'push']) {
    const { exec, calls } = fixture((command, args) => args[0] === operation
      ? { status: 23, stderr: 'operation failed' } : undefined);
    assert.throws(() => publishContainers(env, exec), /failed \(23\).*operation failed/);
    assert.ok(!calls.some(call => call[1] === 'push' && call.at(-1).includes('contact-api')));
  }
});

test('verifies the pushed manifest against the local image and records partial success', () => {
  const directory = mkdtempSync(join(tmpdir(), 'container-summary-'));
  try {
    const summary = join(directory, 'summary.md');
    const { exec } = fixture((command, args) => args.includes('--verbose') && args.at(-1).includes('contact-api')
      ? ok(JSON.stringify({ Descriptor: { digest: manifestDigest }, SchemaV2Manifest: { config: { digest: 'wrong' } } }))
      : undefined);
    assert.throws(() => publishContainers({ ...env, GITHUB_STEP_SUMMARY: summary }, exec), /does not match/);
    const content = readFileSync(summary, 'utf8');
    assert.ok(content.includes(env.GITHUB_SHA));
    assert.ok(content.includes('scppnl/booking-api:1.2.3'));
    assert.ok(content.includes(manifestDigest));
    assert.ok(!content.includes('contact-api'));
  } finally { rmSync(directory, { recursive: true, force: true }); }
  for (const manifest of [
    {}, { Descriptor: { digest: 'invalid' } },
    { Descriptor: { digest: `${manifestDigest}\n` }, SchemaV2Manifest: { config: { digest: configDigest } } },
    { Descriptor: { digest: 123 }, SchemaV2Manifest: { config: { digest: configDigest } } },
  ]) {
    const { exec } = fixture((command, args) => args.includes('--verbose') ? ok(JSON.stringify(manifest)) : undefined);
    assert.throws(() => publishContainers(env, exec), /does not match/);
  }
  const { exec } = fixture((command, args) => args.includes('--verbose') ? ok(JSON.stringify({
    Descriptor: { digest: manifestDigest }, OCIManifest: { config: { digest: configDigest } },
  })) : undefined);
  assert.equal(publishContainers({ ...env, CONTAINERS: '["booking-api","booking-api"]' }, exec).length, 1);
});

test('only main push and manual main events can publish; workflow gates login and push identically', () => {
  for (const ref of ['refs/heads/main', 'refs/heads/feature', 'refs/pull/1/merge']) {
    for (const event of ['push', 'workflow_dispatch', 'pull_request', 'pull_request_target']) {
      const candidate = { ...env, GITHUB_REF: ref, GITHUB_EVENT_NAME: event };
      const eligible = ref === 'refs/heads/main' && ['push', 'workflow_dispatch'].includes(event);
      assert.equal(canPublish(candidate), eligible);
      if (!eligible) {
        const { exec, calls } = fixture();
        assert.throws(() => publishContainers(candidate, exec), /only be published/);
        assert.equal(calls.length, 0);
      }
    }
  }
  const workflow = readFileSync(join(root, '.github/workflows/ci.yml'), 'utf8');
  const gate = "if: github.ref == 'refs/heads/main' && (github.event_name == 'push' || github.event_name == 'workflow_dispatch')";
  for (const name of ['Log in to Docker Hub', 'Publish versioned API images']) {
    assert.ok(workflow.split(`- name: ${name}\n`)[1]?.trimStart().startsWith(gate));
  }
  assert.match(workflow, /username: \$\{\{ vars.DOCKER_HUB_USER \}\}/);
  assert.match(workflow, /password: \$\{\{ secrets.DOCKER_HUB_KEY \}\}/);
});

const prEnv = { GITHUB_REF: 'refs/pull/57/merge', GITHUB_EVENT_NAME: 'pull_request', CONTAINERS: env.CONTAINERS };
const existing = project => (command, args) => command === 'docker' && args[0] === 'manifest'
  && project.some(name => args.at(-1).includes(name)) ? ok('{}') : undefined;

test('the pull request check reports every selected API whose version tag already exists', () => {
  const { exec, calls } = fixture(existing(['booking-api', 'contact-api']));
  assert.throws(() => checkVersions({ ...prEnv, CONTAINERS: '["auth-api","booking-api","contact-api"]' }, exec, () => {}), error => {
    assert.match(error.message, /booking-api: scppnl\/booking-api:1\.2\.3 .*Scpp\.Foundation\.Booking\.Api\.csproj/);
    assert.match(error.message, /contact-api: scppnl\/contact-api:2\.3\.4-rc\.1/);
    assert.doesNotMatch(error.message, /auth-api/);
    return true;
  });
  // Read-only: version lookups and manifest inspection only; no login, image, tag or push.
  assert.ok(calls.every(call => call[0] === 'dotnet' || (call[1] === 'manifest' && !call.includes('--verbose'))));
});

test('the pull request check passes when every tag is unused and needs no publishing setup', () => {
  const { exec, calls } = fixture();
  checkVersions({ CONTAINERS: '["booking-api","contact-api"]' }, exec, () => {});
  assert.equal(calls.filter(call => call[1] === 'manifest').length, 2);
  checkVersions({ CONTAINERS: '[]' }, exec, () => {});
});

test('the pull request check only warns when the registry cannot answer', () => {
  for (const answer of [
    { status: 1, stderr: 'toomanyrequests: You have reached your unauthenticated pull rate limit' },
    { status: 1, stderr: 'unauthorized: authentication required' },
    { status: null, error: new Error('spawnSync docker ETIMEDOUT') },
  ]) {
    const logs = [];
    const { exec } = fixture((command, args) => command === 'docker' && args[0] === 'manifest' ? answer : undefined);
    checkVersions(prEnv, exec, line => logs.push(line));
    assert.equal(logs.length, 2);
    assert.ok(logs.every(line => line.startsWith('::warning::') && line.includes('skipped')));
  }
  // A definitive "exists" still fails even when another API cannot be checked.
  const { exec } = fixture((command, args) => command !== 'docker' || args[0] !== 'manifest' ? undefined
    : args.at(-1).includes('booking-api') ? ok('{}') : { status: 1, stderr: 'toomanyrequests' });
  assert.throws(() => checkVersions(prEnv, exec, () => {}), /booking-api/);
});

test('the pull request check rejects unregistered APIs and invalid versions', () => {
  const { exec } = fixture();
  for (const CONTAINERS of ['null', '["other-api"]', '[1]']) {
    assert.throws(() => checkVersions({ CONTAINERS }, exec, () => {}), /registered APIs|Unexpected/);
  }
  const bad = fixture(command => command === 'dotnet' ? ok('1.2.3+metadata') : undefined);
  assert.throws(() => checkVersions(prEnv, bad.exec, () => {}), /Invalid Docker tag/);
});

test('an existing tag error on main names the baseline CI compared with', () => {
  const { exec } = fixture(existing(['booking-api']));
  assert.throws(() => publishContainers({ ...env, CI_BASELINE: 'cbaf46a' }, exec),
    /booking-api:1\.2\.3 already exists\. Bump .*compar\w+ with cbaf46a/);
  assert.throws(() => publishContainers(env, exec), /already exists\. Bump this API's csproj Version before publishing again\.$/);
});

test('the workflow runs the version check on pull requests only, before the native build', () => {
  const workflow = readFileSync(join(root, '.github/workflows/ci.yml'), 'utf8');
  const step = workflow.split('- name: Check API image versions are unused\n')[1];
  assert.ok(step, 'workflow is missing the version check step');
  assert.ok(step.trimStart().startsWith("if: github.event_name == 'pull_request'"));
  assert.match(step.split('- name:')[0], /run: node eng\/publish-containers\.mjs check/);
  assert.match(step.split('- name:')[0], /CONTAINERS: \$\{\{ needs\.check\.outputs\.containers \}\}/);
  assert.ok(workflow.indexOf('Check API image versions are unused') < workflow.indexOf('Publish native APIs and build images'));
  assert.ok(workflow.indexOf('Check API image versions are unused') < workflow.indexOf('Log in to Docker Hub'));
});
