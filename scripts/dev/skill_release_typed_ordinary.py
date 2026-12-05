"""Structural intake and isolated frozen raw replay for typed ordinary reviews.

This module never runs a native input, invokes a review CLI, writes an artifact,
or changes business/ledger state. Only the explicit reviewed capability families
enter this gate; historical ordinary reviews keep their existing contract.
"""
import copy
import hashlib
import importlib
import json
from pathlib import Path
import re
import subprocess
import sys


TYPED_ORDINARY_KINDS = {'typed-owned-summon-producer', 'typed-pure-target-command'}
# Reviewed tool sets, never skill IDs. Filled only after the formal source sets
# are content-addressed; older accepted versions remain here when tools evolve.
ACCEPTED_TOOLSETS = {
    'typed-owned-summon-producer': {'8016b0beee0102292f5b08a3037e135f4b71c09b42e0a9aa4101e23b1fbad11f',
                                    '8683dbf95806c3fb47d0692bd73d36da1cd3d02c0df73dd2791818579248ce54'},
    'typed-pure-target-command': {'3a960e2b998ee160bc6c39b7b49b75eedf596664f30ae939e977c0b3ff3a42b0'},
}


def require(value, message):
    if not value:
        raise ValueError('Typed ordinary acceptance: '+message)


def digest(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def read(path):
    return json.loads(Path(path).read_text(encoding='utf-8-sig'))


def path_at(root, value):
    require(isinstance(value,str) and value and not Path(value).is_absolute(), 'nonrelative original path')
    path=(root/value).resolve()
    require(path.is_relative_to(root) and path.relative_to(root).as_posix() == value, 'noncanonical original path')
    return path


def checked_tools(root, review, kind):
    rows=review.get('ReviewTools',{}).get('Sources')
    require(isinstance(rows,list) and rows, 'frozen executed dependency set missing')
    require(len({r['OriginalSource'] for r in rows}) == len({r['FrozenSource'] for r in rows}) == len(rows),
            'duplicate executed dependency identity')
    ordered=sorted(rows,key=lambda r:root/r['OriginalSource'])
    tag='\n'.join(r['OriginalSource']+':'+r['Sha256'] for r in ordered)
    identifier=hashlib.sha256(tag.encode()).hexdigest()
    require(identifier in ACCEPTED_TOOLSETS[kind], 'unreviewed frozen capability tool set')
    folder=root/'work/tmp/targeted-command-review-tools'/identifier
    require(folder.is_dir(), 'content-addressed executed tools absent')
    for row in rows:
        original=path_at(root,row['OriginalSource']);frozen=path_at(root,row['FrozenSource'])
        require(frozen.parent == folder and original.name == frozen.name
                and review['OriginalHashes'].get(row['FrozenSource']) == row['Sha256']
                and digest(frozen) == row['Sha256'], 'frozen dependency/source/hash differs')
    required={'review_dedicated_skill_release.py','review_native_skill_release.py',
              'review_targeted_command_skill_release.py','skill_release_tiers.py'}
    if kind == 'typed-owned-summon-producer':required.add('review_owned_summon_producer_skill_release.py')
    require(required <= {Path(r['FrozenSource']).name for r in rows}, 'frozen Python replay closure incomplete')
    return folder


def inspect_review(root, review_path, review, row, inventory):
    kind=row.get('ReviewKind')
    require(kind in TYPED_ORDINARY_KINDS and row.get('InputKind') == 'ordinary'
            and row.get('Status') == '已通过' and row.get('Counted') is True, 'ordinary family identity differs')
    require(review.get('Status') == 'proven' and len(review.get('Records',[])) == 1,
            'exact single proven formal output required')
    facts=('CurrentOwnedSummonProducerQualified','ActualNewOwnedBirths','ExactSelectedTemplateSources',
           'WholeOwnedBirthStreamBijection') if kind == 'typed-owned-summon-producer' else (
           'CurrentTargetCommandQualified','ActualTargetCommandCommitted','SourceActiveAtInvocation',
           'ExactCurrentOwnedRecipients','WholeSummonStreamBijection')
    require(all(row.get('Facts',{}).get(fact) is True for fact in facts),'required typed family fact missing')
    comparable={k:v for k,v in row.items() if k not in ('Review','EvidenceHashes')}
    require(review['Records'][0] == comparable, 'record differs from the formal reviewed record')
    hashes=review.get('OriginalHashes')
    require(isinstance(hashes,dict) and hashes, 'complete original hash bindings missing')
    for value,expected in hashes.items():
        require(isinstance(expected,str) and re.fullmatch(r'[0-9a-f]{64}',expected), 'invalid original SHA256')
        require(digest(path_at(root,value)) == expected, 'original hash changed: '+value)
    formal_relative=review_path.relative_to(root).as_posix()
    require(formal_relative in row['Evidence'] and set(row['Evidence']) == set(hashes)|{formal_relative}
            and len(row['Evidence']) == len(set(row['Evidence'])), 'exact complete original/formal evidence closure missing')
    label='OwnedSummonProducerContract' if kind == 'typed-owned-summon-producer' else 'TargetCommandContract'
    contract=review.get(label,{})
    require(contract.get('SchemaVersion') == 1 and contract.get('Kind') == kind, 'formal typed contract missing')
    required=('Input','Catalog','Inventory','Wrapper','Sources','Admission','Release','Observer')
    if kind == 'typed-owned-summon-producer':required+=('BaseReview','Birth','OrdinaryReplay','Selection','Whole')
    else:required+=('ProducerInput',)
    docs,paths={},{}
    for name in required:
        item=contract.get(name,{})
        require(set(item) == {'Path','Sha256'} and hashes.get(item.get('Path')) == item.get('Sha256'),
                'contract original binding missing: '+name)
        paths[name]=path_at(root,item['Path']);docs[name]=read(paths[name])
    require(docs['Inventory'] == inventory, 'current immutable inventory differs from formal review')
    base=paths['Wrapper'].parent;wrapper=docs['Wrapper']
    require(all(paths[k].parent == base for k in ('Input','Sources','Admission','Release','Observer')),
            'original run documents differ')
    require(row['Batch'] == 'skill-release-'+wrapper['Run'] and wrapper['ExitCode'] == 0
            and wrapper['Branch'] == row['Branch'] == docs['Sources']['Profile']['WeaponExpert']['SelectedBranch']
            and docs['Sources']['Profile']['ClassMask'] == row['ClassMask'], 'actual run/profile/selected branch differs')
    data=docs['Input'].get('NativeInput',docs['Input'])
    require(data['Plan']['Skill'] == row['SkillId'] and data['Plan']['InputKind'] == 'ordinary', 'actual direct input identity differs')
    catalog=docs['Catalog']
    require(catalog.get('StaticOnly') is False and catalog['CoreSha256'].lower() == wrapper['Core'].lower()
            and all(catalog[k] == inventory[k] == docs['Sources'].get(k,catalog[k])
                    for k in ('GameSha256','PackageIndexSha256')), 'static probe or different native resource/Core identity')
    core=Path(catalog['CorePath']).resolve()
    require(core.is_relative_to(root/'work/tmp/targeted-command-catalog-binaries')
            and core.parent.name == wrapper['Core'].lower() and digest(core) == wrapper['Core'].lower()
            and hashes.get(core.relative_to(root).as_posix()) == digest(core)
            and catalog['ExecutedCoreBeforeSha256'] == catalog['ExecutedCoreAfterSha256'] == digest(core),
            'immutable executed same-byte Catalog Core differs')
    fleet=Path(catalog['FleetEvidence']['Path']).resolve()
    require(fleet.is_relative_to(root) and hashes.get(fleet.relative_to(root).as_posix())
            == catalog['FleetEvidence']['Sha256'].lower(),'original fleet hash binding missing')
    maps=[v for v in read(fleet)['services'] if v['role'] == 'map']
    require(len(maps) == 1 and maps[0]['instanceId'] == wrapper['MapInstance'],'actual Map instance differs')
    for name,field in (('BuildProof','BuildProofSha256'),('SourceManifest','SourceManifestSha256')):
        require(hashes.get(wrapper[name]) == wrapper[field].lower(),'actual native build/source pin missing')
    build=read(path_at(root,wrapper['BuildProof']))
    require(build['BuildExitCode'] == 0 and build['Core'].lower() == wrapper['Core'].lower()
            and build['Dll'].lower() == wrapper['Harness'].lower() and build['SourcesFrozen'] is True
            and build['ProductArtifactsFrozen'] is True,'actual harness/product build qualification differs')
    require(hashes.get(build['ProductBuildProof']) == build['ProductBuildProofSha256'].lower(),
            'actual product build proof binding missing')
    product=read(path_at(root,build['ProductBuildProof']))
    require(product['Core'].lower() == wrapper['Core'].lower() and product['SourcesFrozen'] is True
            and hashes.get(product['SourceManifest']) == product['SourceManifestSha256'].lower(),
            'actual product source pin differs')
    require(type(review.get('QpcFrequency')) is int and review['QpcFrequency'] > 0, 'actual QPC domain missing')
    if kind == 'typed-pure-target-command':
        candidates=review.get('Audit',{}).get('CurrentOwnedCandidates')
        require(isinstance(candidates,list) and candidates
                and len({v['NativeBirth']['Actor'] for v in candidates}) == len(candidates)
                and all(type(v.get('ReceivesCommand')) is bool for v in candidates),
                'complete typed current owned candidate set missing')
        require(review['Audit']['Commit']['Pets'] == sorted(v['NativeBirth']['Actor'] for v in candidates
                                                         if v['ReceivesCommand']),
                'committed recipients differ from all qualified matching owned candidates')
    folder=checked_tools(root,review,kind)
    consumer=catalog.get('ProducerPassiveProjection',{}).get('ConsumerBinary')
    require(isinstance(consumer,dict) and consumer,'frozen actual Map consumer contract missing')
    if consumer is not None:
        consumer_path=Path(consumer['Path']).resolve()
        artifacts=path_at(root,product['ArtifactManifest'])
        require(digest(artifacts) == product['ArtifactManifestSha256'].lower(),
                'native product artifact manifest differs from bound product proof')
        map_hashes={v['Hash'].lower() for v in read(artifacts) if Path(v['Path']).name == 'Impact.Map.dll'}
        require(consumer_path.is_relative_to(root/'work/tmp/targeted-command-catalog-binaries')
                and consumer_path.name == 'Impact.Map.dll' and consumer_path.parent.name == consumer['Sha256']
                and map_hashes == {digest(consumer_path)}
                and digest(consumer_path) == consumer['BeforeSha256'] == consumer['AfterSha256'] == consumer['Sha256'],
                'frozen actual Map consumer differs from native product artifact')
        legacy_producer=kind == 'typed-owned-summon-producer' and folder.name == '8016b0beee0102292f5b08a3037e135f4b71c09b42e0a9aa4101e23b1fbad11f'
        if not legacy_producer:
            require(hashes.get(consumer_path.relative_to(root).as_posix()) == digest(consumer_path)
                    and hashes.get(artifacts.relative_to(root).as_posix()) == digest(artifacts),
                    'new capability contract must explicitly bind frozen consumer and native artifacts')
            if kind == 'typed-owned-summon-producer':
                require(type(contract.get('ConsumerClosureVersion')) is int and contract['ConsumerClosureVersion'] == 1,
                        'explicit producer consumer closure contract version missing')
    helper=folder/'export_targeted_command_acceptance_catalog.ps1'
    require(helper.is_file() and digest(helper) == catalog['HelperSha256'].lower(), 'executed Catalog helper differs')
    if kind == 'typed-owned-summon-producer':
        require(digest(paths['Input']) == catalog['ProducerInputSha256'].lower(), 'actual producer Catalog input differs')
    else:
        for name,field in (('Input','InputSha256'),('ProducerInput','ProducerInputSha256')):
            require(digest(paths[name]) == catalog[field].lower(), 'actual Catalog input differs: '+name)
    return folder,docs,paths


def validate_typed_ordinary_record(row, known, saved, root):
    root=Path(root).resolve();inventory=getattr(known,'inventory',None)
    require(inventory is not None, 'current inventory required')
    if saved:
        proof=row.get('Review',{});review_path=path_at(root,proof.get('Path'))
        require(digest(review_path) == proof.get('Sha256'), 'saved formal review hash changed')
        review=read(review_path)
    else:
        pending=getattr(known,'pending_review',None)
        require(pending is not None, 'formal pending review required; facts alone cannot pass')
        review_path,review=pending;review_path=Path(review_path).resolve()
        require(review_path.is_relative_to(root) and read(review_path) == review, 'pending formal review changed')
    inspect_review(root,review_path,review,row,inventory)
    formal_sha=digest(review_path)
    command=[sys.executable,'-I','-B',str(Path(__file__).resolve()),'--worker',str(root),str(review_path),formal_sha]
    completed=subprocess.run(command,cwd=root,capture_output=True,text=True,encoding='utf-8',timeout=60)
    require(completed.returncode == 0, 'isolated frozen raw replay rejected: '+completed.stderr[-1800:])
    result=json.loads(completed.stdout)
    require(result == {'Kind':row['ReviewKind'],'RawReplay':True,'SkillId':row['SkillId']}, 'isolated replay result differs')
    require(digest(review_path) == formal_sha,'formal review changed during isolated replay')


def worker(root, review_path, formal_sha):
    root=Path(root).resolve();review_path=Path(review_path).resolve()
    require(digest(review_path) == formal_sha,'formal review changed before isolated replay')
    review=read(review_path)
    row=review['Records'][0];kind=row['ReviewKind']
    label='OwnedSummonProducerContract' if kind == 'typed-owned-summon-producer' else 'TargetCommandContract'
    inventory=read(path_at(root,review[label]['Inventory']['Path']))
    folder,docs,paths=inspect_review(root,review_path,review,row,inventory)
    # No mutable modules are imported. The frozen general evidence helper's
    # location-derived ROOT is explicitly rebound before dependent imports.
    sys.path.insert(0,str(folder))
    dedicated=importlib.import_module('review_dedicated_skill_release');dedicated.ROOT=root
    command=importlib.import_module('review_targeted_command_skill_release')
    tiers=importlib.import_module('skill_release_tiers')
    base=paths['Wrapper'].parent;data=command.native_input(docs['Input']);actor=data['Receipt']['Character']
    def original(path):
        relative=path.relative_to(root).as_posix()
        require(review['OriginalHashes'].get(relative) == digest(path),'derived original is not hash-bound: '+relative)
        return read(path)
    bundle={'Wrapper':docs['Wrapper'],'Setup':original(base/'setup.json'),'Source':docs['Sources'],
            'Admission':docs['Admission'],'Release':docs['Release'],'Observer':docs['Observer'],
            'Catalog':docs['Catalog'],'Whole':original(base/'frames.json')}
    bundle['AllInputs']=[command.native_input(original(p)) for p in base.glob('*.json')
                         if p.name.startswith(('input-','ordered-input-')) and 'matrix' not in p.name and 'plan' not in p.name]
    bundle['Lines']=[]
    for entry in bundle['Wrapper']['Appends']:
        path=base/entry['File'];relative=path.relative_to(root).as_posix()
        require(review['OriginalHashes'].get(relative) == entry['Sha256'].lower()
                and path.stat().st_size == entry['End']-entry['Start'], 'complete actual Map append identity differs')
        bundle['Lines']+=path.read_text(encoding='utf-8-sig').splitlines()
    qualification=tiers.native_qualification(inventory,bundle['Source'],row['SkillId'],root)
    require(row['RegistrationQualification'] == qualification,'frozen actual selected-interval qualification differs')
    if kind == 'typed-pure-target-command':
        bundle['Input']=data;bundle['ProducerInput']=command.native_input(docs['ProducerInput'])
        producer=bundle['ProducerInput']['Plan']['Skill']
        tiers.native_qualification(inventory,bundle['Source'],producer,root)
        bundle['Birth']=original(base/f'scythe-summon-birth-{actor}-{producer}.json')
        bundle['Candidate']=original(base/f'scythe-command-candidate-{actor}-{row["SkillId"]}.json')
        bundle['Selection']=original(base/f'scythe-selection-{actor}.json')
        result=command.audit_execution(bundle,row['SkillId'],review['QpcFrequency'])
    else:
        producer=importlib.import_module('review_owned_summon_producer_skill_release')
        bundle['ProducerInput']=data;bundle['Birth']=docs['Birth'];bundle['Selection']=docs['Selection']
        family=command.qualify_catalog(bundle,bundle['Catalog']['Command']['Skill'])
        result=producer.audit_birth(bundle,family,review['QpcFrequency'],docs['BaseReview'])
    require(result == review['Audit'],'formal summary differs from full frozen raw replay')
    if kind == 'typed-owned-summon-producer':
        expected=copy.deepcopy(docs['BaseReview']['Records'][0])
        expected['ReviewKind']=kind
        expected['EffectStatus']=f"真实动作{docs['BaseReview']['Audit']['Timing']['Action']}及完整End；本次{result['NewBirthCount']}只新生召唤物模板/主人/来源闭合。"
        expected['Issue']='永久召唤根按原值保留；自主攻击、后续目标命令、完整召唤寿命及图形表现另验。'
        expected['Facts'].update({k:True for k in ('CurrentOwnedSummonProducerQualified','ActualNewOwnedBirths',
                                                  'ExactSelectedTemplateSources','WholeOwnedBirthStreamBijection')})
        expected['Evidence']=list(dict.fromkeys(expected['Evidence']+list(review['OriginalHashes'])+[review_path.relative_to(root).as_posix()]))
        require(expected == row,'producer record/boundary differs from exact raw-audited family result')
    else:
        match=re.fullmatch(r'work/logs/(\d{8})/skill-release-[^/]+',base.relative_to(root).as_posix())
        require(match is not None,'native batch date path unavailable')
        date=match[1]
        require(callable(getattr(command,'make_record',None)),'frozen exact command row projection unavailable')
        expected=command.make_record(bundle,row['SkillId'],result,qualification,review['OriginalHashes'],review_path,date)
        require(expected == row,'command record differs from exact raw-audited family result')
    require(digest(review_path) == formal_sha and all(digest(path_at(root,p)) == h
            for p,h in review['OriginalHashes'].items()),'original/formal evidence changed during isolated replay')
    print(json.dumps({'Kind':kind,'RawReplay':True,'SkillId':row['SkillId']}))


if __name__ == '__main__':
    require(len(sys.argv) == 5 and sys.argv[1] == '--worker', 'isolated worker invocation only')
    worker(sys.argv[2],sys.argv[3],sys.argv[4])
