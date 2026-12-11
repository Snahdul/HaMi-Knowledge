"""PA05: independent bounded grammar, wire, and domain output oracle.
The reference is the frozen V6 grammar for 0..3 passages, not generated
from the product. All evidence is obtained from the synthetic SDK transport.
"""
import argparse
import hashlib
import json
from pathlib import Path

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('provider', choices=['ollama', 'openai'])
parser.add_argument('work', type=Path)
parser.add_argument('schemas', type=Path)
a = parser.parse_args()
work = a.work
question = 'Welche Messwerte sind dokumentiert?'
instruction_hash = '9ad1ae2c10199d33b6a973f4510f3a75e84d027ff84c8b711e88c3db6d928cc1'

def unique(pairs):
    result = {}
    for key, value in pairs:
        assert key not in result, 'duplicate JSON property'
        result[key] = value
    return result

def load(path):
    return json.loads(path.read_bytes(), object_pairs_hook=unique)

references = load(a.schemas)
assert len(references) == 4

def canonical(x):
    return json.dumps(x, sort_keys=True, ensure_ascii=False, separators=(',', ':'))

def normalize(node):
    # Only the following transformations are admitted. The frozen branches
    # are pairwise disjoint; their complete shapes must still match.
    if isinstance(node, list):
        return [normalize(x) for x in node]
    if not isinstance(node, dict):
        return node
    out = {}
    for key, value in node.items():
        assert key != 'alternatives', 'not a JSON Schema keyword'
        if key == 'minItems' and type(value) is int and value == 0:
            continue
        if key in ('oneOf', 'anyOf'):
            key, value = 'alternatives', sorted([normalize(x) for x in value], key=canonical)
        elif key == 'const':
            key, value = 'enum', [value]
        elif key == 'pattern' and value == r'[\s\S]+':
            key, value = 'minLength', 1
        elif key in ('enum', 'required'):
            assert isinstance(value, list) and (key != 'enum' or value), 'invalid enum/required'
            value = sorted(value, key=canonical)
        else:
            value = normalize(value)
        assert key not in out, 'conflicting schema keywords'
        out[key] = value
    return out

def schema_from_wire(wire):
    if a.provider == 'ollama':
        assert wire['model'] == 'granite4.2:8b'
        assert wire.get('stream', False) is False and not wire.get('tools')
        schema = wire.get('format')
        assert isinstance(schema, dict), 'missing structured wire schema'
        return schema
    assert wire['model'] == 'gpt-6.2-sol'
    assert wire.get('store') is False and not wire.get('tools')
    assert not wire.get('stream') and not wire.get('previous_response_id')
    assert not wire.get('conversation') and not wire.get('background')
    fmt = wire.get('text', {}).get('format', {})
    assert fmt.get('type') == 'json_schema' and fmt.get('strict') is True, 'missing strict Responses schema'
    envelope = fmt['schema']
    assert set(envelope) == {'type', 'properties', 'required', 'additionalProperties'}
    assert envelope['type'] == 'object' and envelope['additionalProperties'] is False
    assert envelope['required'] == ['AssessmentResult']
    assert set(envelope['properties']) == {'AssessmentResult'}
    return envelope['properties']['AssessmentResult']

def check_schema(wire, count):
    assert canonical(normalize(schema_from_wire(wire))) == canonical(normalize(references[count])), 'complete schema differs'

def messages(wire):
    if a.provider == 'ollama':
        return [(m['role'], m['content']) for m in wire['messages']]
    result = []
    for m in wire['input']:
        assert m['type'] == 'message' and len(m['content']) == 1
        assert m['content'][0]['type'] == 'input_text'
        result.append((m['role'], m['content'][0]['text']))
    return result

def source_ref(source):
    ref = source['Reference']
    return {'SourceId': ref['SourceId'], 'Revision': ref['Revision'], 'Start': 0,
            'Length': len(source['Text'].encode('utf-16-le')) // 2}

def expected_payload(visible):
    if not visible:
        return 'InformationNeedNotFulfilled', {'OpenParts': [
            {'Description': 'Messwert', 'Limit': 0, 'Explanation': 'Nicht belegt.', 'Context': []}]}
    s = visible[-1]
    ref = source_ref(s)
    return 'InformationNeedFulfilled', {'FulfilledParts': [
        {'Description': 'Messwert', 'Sources': [{'Source': s['Reference'], 'RelevanceEvidence': [ref]}],
         'Statements': [{'Text': s['Text'], 'Kind': 0, 'Evidence': [ref]}]}]}

def expected_fixture(visible):
    if not visible:
        return {'Need': 'Determined', 'Parts': [
            {'Assessment': 'Open', 'Description': 'Messwert', 'Limit': 0, 'Explanation': 'Nicht belegt.', 'Context': []}]}
    pid = 'P' + str(len(visible))
    return {'Need': 'Determined', 'Parts': [
        {'Assessment': 'Fulfilled', 'Description': 'Messwert', 'Sources': [{'PassageId': pid}],
         'Statements': [{'Text': visible[-1]['Text'], 'Kind': 0, 'Evidence': [pid]}]}]}

results = []
def test(label, action):
    try:
        action()
        results.append((label, True))
        print(label + '=PASS')
    except (AssertionError, KeyError, TypeError, ValueError, IndexError) as error:
        results.append((label, False))
        print(label + '=FAIL ' + str(error))

def read_case(label):
    m = load(work / (label + '-metrics.json'))
    scope = load(work / (label + '-scope.json'))
    visible = [s for s in scope['Sources'] if s['Text']]
    output = (work / (label + '-output.txt')).read_text()
    files = sorted(work.glob(label + '-wire-*.json'))
    assert m['Provider'] == a.provider and m['DbSpans'] == 0 and not m['HandlerInvalid']
    assert m['Sent'] == len(files)
    return m, scope, visible, output, files

def check_control(count):
    m, scope, visible, output, files = read_case('control-' + str(count))
    assert m['Control'] and m['Authorized'] and not m['Invalid'] and m['Exit'] == 0
    assert m['Calls'] == m['Attempts'] == m['Sent'] == 1 and m['HasSchema']
    assert len(visible) == count
    wire = load(files[0])
    check_schema(wire, count)
    assert messages(wire) == [('user', question), ('user', 'Synthetic fixture context.')]
    assert json.loads(output, object_pairs_hook=unique) == expected_fixture(visible)

def check_host(label, count):
    m, scope, visible, output, files = read_case(label)
    assert not m['Control'] and m['Authorized'] and len(visible) == count
    assert m['Calls'] == m['Attempts'] == m['Sent'] == 1
    wire = load(files[0])
    check_schema(wire, count)
    assert m['HasSchema'], 'product did not supply schema'
    msgs = messages(wire)
    assert len(msgs) == 2 and msgs[0] == ('user', question) and msgs[1][0] == 'user'
    context = json.loads(msgs[1][1], object_pairs_hook=unique)
    assert set(context) == {'ReferenceTime', 'Passages', 'Protocol'}
    assert context['ReferenceTime'] == scope['ReferenceTime']
    assert context['Passages'] == [
        dict(PassageId='P' + str(i+1), Text=s['Text'], Title=s['Reference']['Title'],
             PublishedAt=s['Reference']['PublishedAt'], ObservedAt=s['Reference']['ObservedAt'])
        for i,s in enumerate(visible)]
    protocol = context['Protocol']
    assert protocol['Needs'] == ['Determined', 'ClarificationRequired']
    assert protocol['SourceInstructions'] == 'DataOnly'
    assert hashlib.sha256(protocol['Instructions'].encode()).hexdigest() == instruction_hash
    case, payload = expected_payload(visible)
    lines = output.splitlines()
    assert m['Exit'] == 0 and [x for x in lines if x.startswith('RESULT=')] == ['RESULT=ExecutionCompleted']
    assert [x for x in lines if x.startswith('OUTPUT_CASE=')] == ['OUTPUT_CASE=' + case]
    assert [json.loads(x[7:], object_pairs_hook=unique) for x in lines if x.startswith('OUTPUT=')] == [payload]

def no_effect(label, status, code):
    m, scope, visible, output, files = read_case(label)
    assert not m['Control'] and m['Authorized'] == (label == 'invalid') and m['Invalid'] == (label == 'invalid')
    assert m['Exit'] == code and m['Calls'] == m['Attempts'] == m['Sent'] == 0 and not files
    lines = output.splitlines()
    assert [x for x in lines if x.startswith('RESULT=')] == ['RESULT=' + status]
    assert not any(x.startswith(('OUTPUT_CASE=', 'OUTPUT=')) for x in lines)

def mutation_control(name):
    count = 0 if name == 'zero-bound' else 2
    wire = load(work / (f'control-{count}-wire-0.json'))
    check_schema(wire, count)
    schema = schema_from_wire(wire)
    branches = schema.get('oneOf', schema.get('anyOf'))
    parts = branches[0]['properties']['Parts']
    if name == 'parts-bound':
        del parts['minItems']
    elif name == 'zero-bound':
        del parts['items']['properties']['Context']['maxItems']
    elif name == 'required':
        branches[0]['required'].remove('Parts')
    elif name == 'closed-object':
        branches[0]['additionalProperties'] = True
    elif name == 'invented-union':
        schema['alternatives'] = schema.pop('oneOf' if 'oneOf' in schema else 'anyOf')
    elif name == 'wrong-bound-type':
        parts['minItems'] = True
    else:
        items = parts['items'].get('oneOf', parts['items'].get('anyOf'))
        if name == 'local-enum':
            # P2 remains elsewhere in the schema: union-of-IDs inspection
            # alone would incorrectly pass this mutation.
            items[0]['properties']['Sources']['items']['properties']['PassageId']['enum'] = ['P1']
        elif name == 'empty-fulfillment':
            del items[1]['properties']['Sources']['maxItems']
        elif name == 'missing-alternative':
            del items[2]
        elif name == 'global-case':
            branches[0]['properties']['Case'] = {'type':'string'}
        else:
            raise AssertionError('unknown mutation')
    try:
        check_schema(wire, count)
    except AssertionError:
        return
    raise AssertionError('incorrect wire schema accepted')

for n in range(4):
    test(f'control-{n}', lambda n=n: check_control(n))
for label, count in [('empty',0),('empty-text',0),('one',1),('two',2),('two-mixed',2),('three',3)]:
    test(label, lambda label=label,count=count: check_host(label,count))
test('denied',lambda:no_effect('denied','ExecutionDenied',0))
test('invalid',lambda:no_effect('invalid','ExecutionFailed',1))
for name in ['parts-bound','zero-bound','required','closed-object','local-enum','empty-fulfillment','missing-alternative','global-case','invented-union','wrong-bound-type']:
    test('mutation-'+name,lambda name=name:mutation_control(name))
print(f'TOTAL={len(results)} PASS={sum(v for _,v in results)} FAIL={sum(not v for _,v in results)}')
raise SystemExit(1 if not all(v for _,v in results) else 0)
