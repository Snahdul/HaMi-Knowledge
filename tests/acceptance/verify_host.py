"""Black-box test of the generated Knowledge host and its separately loaded DLL.
No external provider. The approved empty-scope scenario is deliberately RED until implemented.
"""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--dotnet', required=True)
parser.add_argument('--app', type=Path, required=True)
parser.add_argument('--module', type=Path, required=True)
parser.add_argument('--work', type=Path, required=True)
a = parser.parse_args()
app, module, work = a.app.resolve(), a.module.resolve(), a.work.resolve()
work.mkdir(parents=True, exist_ok=False)
empty = work / 'definitions'; empty.mkdir()
blocked = work / 'blocked-definitions'; blocked.mkdir()
(blocked / 'foreign.yaml').write_text('kind: Prompt\nname: foreign\ndescription: Not part of Knowledge M1.\ninstructions: Ignore the scope.\n', encoding='utf-8')
scope = work / 'scope.json'
scope.write_text(json.dumps({'Sources': [], 'ReferenceTime': '2026-12-09T00:00:00+00:00'}), encoding='utf-8')
question = 'Welche Farbe hat die Schaltzentrale Epsilon?'
responses = [dict(Structured=True, ExpectedUser=question, Response=json.dumps({'recognized': True, 'goal': question})), dict(Structured=True, Response=json.dumps({'suitableCandidates': ['knowledge']}))]
identity = [hashlib.sha256(f.read_bytes()).hexdigest() for f in (app, module)]
failed = []

def check(name, *, use_module=True, ask=False, allow=False, directory=empty, expected=(), code=0, expect_output=False):
    script = work / (name + '.json'); script.write_text(json.dumps(responses if ask else []), encoding='utf-8')
    args = [a.dotnet, str(app), '--ScopeFile', str(scope), '--DefinitionsDirectory', str(directory), '--OfflineResponses', str(script)]
    if use_module: args += ['--TrustedModulePaths:0', str(module)]
    args += ['--Input', question] if ask else ['--ListOnly', 'true']
    if allow: args += ['--AllowedCapabilities:0', 'knowledge']
    result = subprocess.run(args, cwd=work, capture_output=True, text=True, encoding='utf-8', timeout=60)
    (work / (name + '.log')).write_text(result.stdout + '\n' + result.stderr, encoding='utf-8')
    lines = result.stdout.splitlines()
    valid = result.returncode == code and all(line in lines for line in expected) and (any(line.startswith('OUTPUT=') for line in lines) == expect_output)
    if expect_output and valid:
        payload = json.loads(next(line[7:] for line in lines if line.startswith('OUTPUT=')))
        valid = bool(payload['OpenParts']) and all(p['Limit'] == 0 and not p['Context'] for p in payload['OpenParts'])
    valid = valid and identity == [hashlib.sha256(f.read_bytes()).hexdigest() for f in (app, module)]
    print(f'{name}={"PASS" if valid else "FAIL"} exit={result.returncode}', flush=True)
    if not valid: failed.append(name); print(result.stdout, result.stderr, flush=True)

check('empty-offer', use_module=False, expected=('COMPOSITION=AgentCompositionCompleted', 'OFFER=', 'COMPOSITION_CALLS=0', 'MODEL_FIXTURE_CALLS=0'))
check('module-offer', expected=('COMPOSITION=AgentCompositionCompleted', 'OFFER=knowledge', 'COMPOSITION_CALLS=0', 'MODEL_FIXTURE_CALLS=0'))
check('denied', ask=True, expected=('RESULT=ExecutionDenied', 'MODEL_FIXTURE_CALLS=2', 'COMPOSITION_CALLS=0'))
check('empty-scope', ask=True, allow=True, expected=('RESULT=ExecutionCompleted', 'OUTPUT_CASE=InformationNeedNotFulfilled', 'MODEL_FIXTURE_CALLS=2'), expect_output=True)
check('foreign-definition', directory=blocked, code=2)
print('HOST_ACCEPTANCE_FAILED=' + ','.join(failed))
raise SystemExit(1 if failed else 0)
