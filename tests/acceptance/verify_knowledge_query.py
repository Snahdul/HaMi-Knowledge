"""Additive #9 public host acceptance oracles. Synthetic data, offline only."""
import argparse
import hashlib
import json
import os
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
definitions = work / 'definitions'
definitions.mkdir()
time = '2026-12-11T00:00:00+00:00'
question = 'Welchen Port hat Lumen?'
reference = {'SourceId': 'lumen', 'Revision': 'v2', 'Locator': 'probe:lumen/v2'}
source = {'Reference': reference, 'Text': 'Lumen hat Port 4711.'}
def save(name, value):
    path = work / (name + '.json')
    path.write_text(json.dumps(value, ensure_ascii=False), encoding='utf-8')
    return path
def scope(name, sources):
    return save(name, {'Sources': sources, 'ReferenceTime': time})
positive = scope('positive', [source])
empty = scope('empty', [])
duplicate = scope('duplicate', [source, source])
oversize = scope('oversize', [dict(Reference=dict(reference, SourceId=str(i)), Text='irrelevant') for i in range(4)])
def open_part(text):
    return {'Description': text, 'Limit': 0, 'Explanation': 'Keine ausreichende Evidenz.', 'Context': []}
part = {'Description': question, 'Sources': [], 'Statements': [
    {'Text': source['Text'], 'Kind': 0, 'Evidence': [{'SourceId': 'lumen', 'Revision': 'v2', 'Start': 0, 'Length': 20}]}]}
fulfilled = {'Case': 'InformationNeedFulfilled', 'FulfilledParts': [part]}
partial = {'Case': 'InformationNeedPartiallyFulfilled', 'FulfilledParts': [part],
           'OpenParts': [open_part('Welche Farbe hat Lumen?')]}
missing = {'Case': 'InformationNeedNotFulfilled', 'OpenParts': [open_part(question)]}
clarification = {'Case': 'InformationNeedClarificationRequired', 'Question': 'Welches System meinst du?', 'Context': []}
# Expected domain payloads remain independent of model-response fixtures.
wire_part = {'Assessment': 'Fulfilled', 'Description': question, 'Sources': [],
             'Statements': [{'Text': source['Text'], 'Kind': 0, 'Evidence': ['P1']}]}
wire_open = {'Assessment': 'Open', 'Description': question, 'Limit': 0,
             'Explanation': 'Keine ausreichende Evidenz.', 'Context': []}
wire_fulfilled = {'Need': 'Determined', 'Parts': [wire_part]}
wire_partial = {'Need': 'Determined', 'Parts': [wire_part, dict(wire_open, Description='Welche Farbe hat Lumen?')]}
wire_missing = {'Need': 'Determined', 'Parts': [wire_open]}
wire_clarification = {'Need': 'ClarificationRequired', 'Question': 'Welches System meinst du?', 'Context': []}
bad = json.loads(json.dumps(wire_fulfilled))
bad['Parts'][0]['Statements'][0]['Evidence'] = ['P2']
def response(value, structured=True):
    return {'Structured': structured, 'Response': json.dumps(value, ensure_ascii=False)}
def prelude(text):
    return [dict(response({'recognized': True, 'goal': text}, True), ExpectedUser=text),
            response({'suitableCandidates': ['knowledge']}, True)]
identity = [hashlib.sha256(f.read_bytes()).hexdigest() for f in (app, module)]
results = []
# Environment must not smuggle an ambient host configuration into the fixture.
env = {k:v for k,v in os.environ.items() if not k.lower().startswith(('mode','input','scopefile','databasescopefile','offlineresponses','trustedmodulepaths','allowedcapabilities','definitionsdirectory','listonly','connectionstrings'))}
def check(name, *, text=question, mode='KnowledgeQuery', sources=positive, use_module=True,
          allow=True, list_only=False, script=(), status=None, code=0, calls=None, answer=None):
    f = save(name, list(script))
    args = [a.dotnet, str(app), '--ScopeFile', str(sources), '--DefinitionsDirectory', str(definitions),
            '--OfflineResponses', str(f)]
    if mode is not None: args += ['--Mode', mode]
    if use_module: args += ['--TrustedModulePaths:0', str(module)]
    if allow: args += ['--AllowedCapabilities:0', 'knowledge']
    if text is not None: args += ['--Input', text]
    if list_only: args += ['--ListOnly', 'true']
    r = subprocess.run(args, cwd=work, env=env, capture_output=True, text=True, encoding='utf-8', timeout=60)
    (work / (name+'.log')).write_text(r.stdout+'\n'+r.stderr, encoding='utf-8')
    lines = r.stdout.splitlines()
    actual_status = [line[7:] for line in lines if line.startswith('RESULT=')]
    payloads = [json.loads(line[7:]) for line in lines if line.startswith('OUTPUT=')]
    cases = [line[12:] for line in lines if line.startswith('OUTPUT_CASE=')]
    valid = r.returncode == code and actual_status == ([] if status is None else [status])
    if calls is not None:
        valid &= f'MODEL_FIXTURE_CALLS={calls}' in lines and 'COMPOSITION_CALLS=0' in lines
    elif code == 2:
        valid &= not any(line.startswith('MODEL_FIXTURE_CALLS=') and line != 'MODEL_FIXTURE_CALLS=0' for line in lines)
    if answer is None:
        valid &= not payloads and not cases
    else:
        valid &= cases == [answer['Case']] and payloads == [{k:v for k,v in answer.items() if k != 'Case'}]
    valid &= identity == [hashlib.sha256(f.read_bytes()).hexdigest() for f in (app,module)]
    results.append((name,bool(valid)))
    print(f'{name}={"PASS" if valid else "FAIL"} exit={r.returncode} status={actual_status}', flush=True)

check('D01-fulfilled', script=[response(wire_fulfilled)],status='ExecutionCompleted',calls=1,answer=fulfilled)
check('D02-partial',text=question+' Welche Farbe hat Lumen?',script=[response(wire_partial)],status='ExecutionCompleted',calls=1,answer=partial)
check('D02-empty',sources=empty,script=[response(wire_missing)],status='ExecutionCompleted',calls=1,answer=missing)
check('D02-clarification',text='Welchen Port hat er?',sources=empty,script=[response(wire_clarification)],status='ExecutionCompleted',calls=1,answer=clarification)
check('D03-denied',allow=False,status='ExecutionDenied',calls=0)
check('D03-no-offer',use_module=False,status='NoSuitableRoute',calls=0)
check('D03-missing',text=None,status='InputMissing',calls=0)
check('D03-blank',text='   ',status='BlankInput',calls=0)
check('D03-invalid-mode',mode='UnknownMode',code=2)
check('D03-list-only',list_only=True,calls=0)
check('D05-foreign-citation',script=[response(bad)],status='ExecutionFailed',code=1,calls=1)
check('D05-invalid-scope',sources=duplicate,status='ExecutionFailed',code=1,calls=0)
check('D05-oversize-scope',sources=oversize,status='ExecutionFailed',code=1,calls=0)
check('D05-provider-failure',status='ExecutionFailed',code=1,calls=1)
check('D06-default',mode=None,script=[*prelude(question),response(wire_fulfilled)],status='ExecutionCompleted',calls=3,answer=fulfilled)
check('D06-explicit-agentic',mode='Agentic',script=[*prelude(question),response(wire_fulfilled)],status='ExecutionCompleted',calls=3,answer=fulfilled)
check('D06-agentic-no-route',mode='Agentic',script=[prelude(question)[0],response({'suitableCandidates':[]},True)],status='NoSuitableRoute',calls=2)
print('TOTAL='+str(len(results))+' PASS='+str(sum(v for _,v in results))+' FAIL='+str(sum(not v for _,v in results)))
raise SystemExit(1 if any(not v for _,v in results) else 0)
