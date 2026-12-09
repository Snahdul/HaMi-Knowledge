"""Materialize only the selected source data and questions, never the evaluator's gold data."""
import argparse
import hashlib
import json
from pathlib import Path

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--real-snapshot', type=Path, required=True)
parser.add_argument('--work', type=Path, required=True)
args = parser.parse_args()
fixtures = Path(__file__).resolve().parent
repo = fixtures.parent.parent
work = args.work.resolve()
assert not work.is_relative_to(repo), 'Keep materialized scopes outside the repository.'
plan = json.loads((fixtures / 'cases.json').read_text(encoding='utf-8'))
real_bytes = args.real_snapshot.read_bytes()
assert hashlib.sha256(real_bytes).hexdigest() == plan['realSnapshotSha256'], 'Unexpected real-source snapshot.'
real = json.loads(real_bytes)
controls = json.loads((fixtures / 'control-sources.json').read_text(encoding='utf-8'))
assert real['ReferenceTime'] == controls['ReferenceTime'] == plan['ReferenceTime']
all_sources = real['Sources'] + controls['Sources']
by_id = {source['Reference']['SourceId']: source for source in all_sources}
assert len(by_id) == len(all_sources)
excluded = json.loads((fixtures / 'excluded-source.json').read_text(encoding='utf-8'))
assert excluded['Reference']['SourceId'] not in by_id
work.mkdir(mode=0o700, parents=True, exist_ok=False)
manifest = []
for case in plan['cases']:
    if case.get('mode') == 'blocked':
        print(case['id'], 'BLOCKED', case['reason'])
        continue
    ids = case['scope']
    assert len(set(ids)) == len(ids) and set(ids) <= by_id.keys()
    assert set(case['requiredSources']) <= set(ids)
    directory = work / case['id']; directory.mkdir()
    selected = {'Sources': [by_id[id] for id in ids], 'ReferenceTime': plan['ReferenceTime']}
    scope = directory / 'scope.json'
    scope.write_text(json.dumps(selected, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    question = directory / 'question.txt'; question.write_text(case['question'] + '\n', encoding='utf-8')
    assert set(json.loads(scope.read_text(encoding='utf-8'))) == {'Sources', 'ReferenceTime'}
    assert 'ZEPHYR-NOT-ADMITTED-7315' not in scope.read_text(encoding='utf-8')
    manifest.append({'case': case['id'], 'scopeSha256': hashlib.sha256(scope.read_bytes()).hexdigest(),
                     'questionSha256': hashlib.sha256(question.read_bytes()).hexdigest(),
                     'sourceIds': ids})
    print(case['id'], 'PREPARED', len(ids))
(work / 'input-manifest.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8')
print('PREPARED_CASES=' + str(len(manifest)))
