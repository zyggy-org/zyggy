// Tests of scripts/mutation-check.mjs's pure parts: node --test scripts/mutation-check.test.mjs
import { test } from 'node:test';
import assert from 'node:assert/strict';

import { parseArgs, pickRunner, projectProbe, specLocation, strykerConfig } from './mutation-check.mjs';

const base = ['--slice', '5', '--base', 'abc123'];

test('parseArgs: keeps the original options', () => {
  const o = parseArgs([...base, '--feature', '62-x', '--files', 'src/A.cs', 'src/B.cs']);
  assert.equal(o.slice, '5');
  assert.equal(o.base, 'abc123');
  assert.equal(o.feature, '62-x');
  assert.deepEqual(o.files, ['src/A.cs', 'src/B.cs']);
  assert.equal(o.runner, undefined);
  assert.equal(o.testProjects, null);
  assert.equal(o.testFilter, undefined);
});

test('parseArgs: --runner takes vstest or mtp', () => {
  assert.equal(parseArgs([...base, '--runner', 'vstest']).runner, 'vstest');
  assert.equal(parseArgs([...base, '--runner', 'mtp']).runner, 'mtp');
  assert.throws(() => parseArgs([...base, '--runner', 'nunit']), /--runner/);
});

test('parseArgs: --test-project takes one or more .csproj paths', () => {
  const o = parseArgs([...base, '--test-project', 'tests/A/A.csproj', 'tests\\B\\B.csproj', '--runner', 'vstest']);
  assert.deepEqual(o.testProjects, ['tests/A/A.csproj', 'tests/B/B.csproj']);
  assert.throws(() => parseArgs([...base, '--test-project']), /--test-project/);
  assert.throws(() => parseArgs([...base, '--test-project', 'tests/A/A.dll']), /--test-project/);
});

test('parseArgs: --test-filter takes a dotnet test filter expression', () => {
  assert.equal(parseArgs([...base, '--test-filter', 'FullyQualifiedName~WorkTests']).testFilter, 'FullyQualifiedName~WorkTests');
  assert.throws(() => parseArgs([...base, '--test-filter']), /--test-filter/);
});

test('parseArgs: --feature accepts a single-file spec name with its .md', () => {
  assert.equal(parseArgs([...base, '--feature', '62-job-round-trip-friction.md']).feature, '62-job-round-trip-friction');
});

test('specLocation: the folder layout <specs>/<F>/spec.md', () => {
  const exists = (p) => p === '_specs/62-x/spec.md';
  assert.deepEqual(specLocation('_specs', '62-x', exists), { spec: '_specs/62-x/spec.md', evidenceDir: '_specs/62-x' });
});

test('specLocation: the single-file layout <specs>/<F>.md keeps evidence in <specs>/<F>/', () => {
  const exists = (p) => p === '_specs/62-x.md';
  assert.deepEqual(specLocation('_specs', '62-x', exists), { spec: '_specs/62-x.md', evidenceDir: '_specs/62-x' });
});

test('specLocation: the folder layout wins when both exist; null when neither does', () => {
  assert.equal(specLocation('_specs', '62-x', () => true).spec, '_specs/62-x/spec.md');
  assert.equal(specLocation('_specs', '62-x', () => false), null);
});

const project = (isTestingPlatform, ...packages) => ({ isTestingPlatform, packages });

test('projectProbe: reads dotnet msbuild -getProperty -getItem JSON, after any restore output', () => {
  const output = 'Determining projects to restore...\n  All projects are up-to-date for restore.\n{\n  "Properties": { "IsTestingPlatformApplication": "false" },\n  "Items": { "PackageReference": [ { "Identity": "xunit.v3", "Version": "4.0.1" }, { "Identity": "NSubstitute" } ] }\n}\n';
  assert.deepEqual(projectProbe(output), { isTestingPlatform: 'false', packages: ['xunit.v3', 'NSubstitute'] });
  assert.equal(projectProbe('no json here'), null);
});

test('pickRunner: the option wins', () => {
  assert.deepEqual(pickRunner('vstest', [project('true', 'xunit.v3')]), { runner: 'vstest' });
});

test('pickRunner: vstest for VSTest-only projects (xunit 2, NUnit, MSTest without the testing platform)', () => {
  assert.equal(pickRunner(undefined, [project('false', 'xunit', 'xunit.runner.visualstudio'), project('', 'NUnit')]).runner, 'vstest');
});

test('pickRunner: mtp when the projects are testing platform applications', () => {
  assert.equal(pickRunner(undefined, [project('true', 'MSTest'), project('True', 'NUnit')]).runner, 'mtp');
});

test('pickRunner: mtp for xunit.v3 and TUnit even when IsTestingPlatformApplication is false', () => {
  // xunit.v3 runs its tests in the test executable, out of the VSTest host, where Stryker.NET's VSTest runner cannot activate mutants
  assert.equal(pickRunner(undefined, [project('false', 'xunit.v3', 'xunit.runner.visualstudio', 'Microsoft.NET.Test.Sdk')]).runner, 'mtp');
  assert.equal(pickRunner(undefined, [project('false', 'xunit.v3.core')]).runner, 'mtp');
  assert.equal(pickRunner(undefined, [project('', 'TUnit')]).runner, 'mtp');
});

test('pickRunner: a mix of runners is an error naming --runner', () => {
  assert.match(pickRunner(undefined, [project('false', 'xunit.v3'), project('false', 'xunit')]).error, /--runner/);
});

test('strykerConfig: the test filter goes into the config', () => {
  assert.deepEqual(strykerConfig({ testFilter: 'FullyQualifiedName~X|FullyQualifiedName~Y' }), {
    'stryker-config': { 'test-case-filter': 'FullyQualifiedName~X|FullyQualifiedName~Y' },
  });
});
