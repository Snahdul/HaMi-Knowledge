"""Black-box test of the generated Knowledge host and its separately loaded DLL.
No external provider. AT06 uses one authorized Knowledge request for free text; AT13 tests clarification.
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
ambiguous = 'Welchen Port hat er?'
def responses(ask_text, answer):
    result = [dict(Structured=True, ExpectedUser=ask_text, Response=json.dumps({'recognized': True, 'goal': ask_text})), dict(Structured=True, Response=json.dumps({'suitableCandidates': ['knowledge']}))]
    if answer is not None:
        result.append(dict(Structured=True, Response=json.dumps(answer)))
    return result
not_fulfilled = {'Case': 'InformationNeedNotFulfilled', 'OpenParts': [{'Description': question, 'Limit': 0, 'Explanation': 'Keine ausreichende Evidenz.', 'Context': []}]}
clarification = {'Case': 'InformationNeedClarificationRequired', 'Question': 'Welchen Server meinst du?', 'Context': []}
port_question = 'Welchen Port hat Lumen?'
port_scope = work / 'port-scope.json'
port_scope.write_text(json.dumps({'Sources': [{'Reference': {'SourceId': 'lumen', 'Revision': 'v2', 'Locator': 'probe:lumen/v2'}, 'Text': 'Port 4711.'}], 'ReferenceTime': '2026-12-09T00:00:00+00:00'}), encoding='utf-8')
port_answer = {'Case': 'InformationNeedFulfilled', 'FulfilledParts': [{'Description': port_question, 'Sources': [], 'Statements': [{'Text': 'Port 4711.', 'Kind': 0, 'Evidence': [{'SourceId': 'lumen', 'Revision': 'v2', 'Start': 0, 'Length': 10}]}]}]}
# Public domain payloads above are independent acceptance oracles. Wire fixtures
# below have only local model-facing IDs and assessment alternatives.
wire_missing = {'Need': 'Determined', 'Parts': [{'Assessment': 'Open', 'Description': question,
    'Limit': 0, 'Explanation': 'Keine ausreichende Evidenz.', 'Context': []}]}
wire_clarification = {'Need': 'ClarificationRequired', 'Question': 'Welchen Server meinst du?', 'Context': []}
wire_port = {'Need': 'Determined', 'Parts': [{'Assessment': 'Fulfilled', 'Description': port_question,
    'Sources': [], 'Statements': [{'Text': 'Port 4711.', 'Kind': 0, 'Evidence': ['P1']}]}]}
wire_by_answer = [(not_fulfilled, wire_missing), (clarification, wire_clarification), (port_answer, wire_port)]
identity = [hashlib.sha256(f.read_bytes()).hexdigest() for f in (app, module)]
failed = []

def check(name, *, use_module=True, ask=False, allow=False, directory=empty, expected=(), code=0, expect_output=False, ask_text=question, answer=None, scope_file=scope):
    wire = next((w for expected, w in wire_by_answer if answer is expected), answer)
    script = work / (name + '.json'); script.write_text(json.dumps(responses(ask_text, wire) if ask else []), encoding='utf-8')
    args = [a.dotnet, str(app), '--ScopeFile', str(scope_file), '--DefinitionsDirectory', str(directory), '--OfflineResponses', str(script)]
    if use_module: args += ['--TrustedModulePaths:0', str(module)]
    args += ['--Input', ask_text] if ask else ['--ListOnly', 'true']
    if allow: args += ['--AllowedCapabilities:0', 'knowledge']
    result = subprocess.run(args, cwd=work, capture_output=True, text=True, encoding='utf-8', timeout=60)
    (work / (name + '.log')).write_text(result.stdout + '\n' + result.stderr, encoding='utf-8')
    lines = result.stdout.splitlines()
    if ask and use_module and directory == empty:
        expected = (*expected, 'COMPOSITION=AgentCompositionCompleted', 'OFFER=knowledge', 'COMPOSITION_CALLS=0')
    valid = result.returncode == code and all(line in lines for line in expected) and (any(line.startswith('OUTPUT=') for line in lines) == expect_output)
    if expect_output and valid:
        payload = json.loads(next(line[7:] for line in lines if line.startswith('OUTPUT=')))
        if answer is port_answer:
            valid = payload.get('FulfilledParts') == port_answer['FulfilledParts']
        elif answer is clarification:
            valid = payload.get('Question') == clarification['Question'] and payload.get('Context') == []
        else:
            valid = bool(payload['OpenParts']) and all(p['Limit'] == 0 and not p['Context'] and p['Description'] == ask_text for p in payload['OpenParts'])
    valid = valid and identity == [hashlib.sha256(f.read_bytes()).hexdigest() for f in (app, module)]
    print(f'{name}={"PASS" if valid else "FAIL"} exit={result.returncode}', flush=True)
    if not valid: failed.append(name); print(result.stdout, result.stderr, flush=True)

check('empty-offer', use_module=False, expected=('COMPOSITION=AgentCompositionCompleted', 'OFFER=', 'COMPOSITION_CALLS=0', 'MODEL_FIXTURE_CALLS=0'))
check('module-offer', expected=('COMPOSITION=AgentCompositionCompleted', 'OFFER=knowledge', 'COMPOSITION_CALLS=0', 'MODEL_FIXTURE_CALLS=0'))
check('denied', ask=True, expected=('RESULT=ExecutionDenied', 'MODEL_FIXTURE_CALLS=2', 'COMPOSITION_CALLS=0'))
check('empty-scope', ask=True, allow=True, expected=('RESULT=ExecutionCompleted', 'OUTPUT_CASE=InformationNeedNotFulfilled', 'MODEL_FIXTURE_CALLS=3'), expect_output=True, answer=not_fulfilled)
check('ambiguous-empty-scope', ask=True, allow=True, ask_text=ambiguous, expected=('RESULT=ExecutionCompleted', 'OUTPUT_CASE=InformationNeedClarificationRequired', 'MODEL_FIXTURE_CALLS=3'), expect_output=True, answer=clarification)
check('nonempty-scope', ask=True, allow=True, ask_text=port_question, scope_file=port_scope, expected=('RESULT=ExecutionCompleted', 'OUTPUT_CASE=InformationNeedFulfilled', 'MODEL_FIXTURE_CALLS=3'), expect_output=True, answer=port_answer)
bad_citation = json.loads(json.dumps(wire_port))
bad_citation['Parts'][0]['Statements'][0]['Evidence'] = ['P2']
check('nonempty-denied', ask=True, ask_text=port_question, scope_file=port_scope,
      expected=('RESULT=ExecutionDenied', 'MODEL_FIXTURE_CALLS=2'))
check('nonempty-invalid-citation', ask=True, allow=True, ask_text=port_question, scope_file=port_scope,
      expected=('RESULT=ExecutionFailed', 'MODEL_FIXTURE_CALLS=3'), code=1, answer=bad_citation)
check('foreign-definition', directory=blocked, code=2)
print('HOST_ACCEPTANCE_FAILED=' + ','.join(failed))
raise SystemExit(1 if failed else 0)
