"""Build a lossless catalog snapshot from the CI ZIP using Python stdlib."""
import argparse, hashlib, json, sqlite3, zipfile
from pathlib import Path
from contextlib import closing


def canon(value):
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(',', ':'))


def sha(data):
    return hashlib.sha256(data).hexdigest()


def import_ngc_locks(db, doc):
    db.execute('CREATE TABLE ngc_team_lock(template_id TEXT NOT NULL REFERENCES ngc_template(id), ordinal INTEGER NOT NULL, species INTEGER NOT NULL, condition_code INTEGER NOT NULL, condition TEXT NOT NULL, raw_json TEXT NOT NULL, PRIMARY KEY(template_id,ordinal))')
    db.execute('CREATE TABLE ngc_npc_lock(template_id TEXT NOT NULL, team_ordinal INTEGER NOT NULL, ordinal INTEGER NOT NULL, species INTEGER NOT NULL, nature INTEGER NOT NULL, gender INTEGER NOT NULL, ratio INTEGER NOT NULL, state INTEGER NOT NULL, frames_consumed INTEGER NOT NULL, unconstrained_pid INTEGER NOT NULL, raw_json TEXT NOT NULL, PRIMARY KEY(template_id,team_ordinal,ordinal), FOREIGN KEY(template_id,team_ordinal) REFERENCES ngc_team_lock(template_id,ordinal))')
    db.execute('CREATE TABLE ngc_ereader_fixed(template_id TEXT PRIMARY KEY REFERENCES ngc_template(id), nature INTEGER NOT NULL, gender INTEGER NOT NULL, language INTEGER NOT NULL, ivs_json TEXT NOT NULL)')
    db.execute('CREATE INDEX ngc_npc_species ON ngc_npc_lock(species)')
    for r in doc['rows']:
        teams=r['teams']; fixed=r['fixedAttributes']; key=r['id']
        assert r['shadowIndex'] is not None or not teams
        assert [t['ordinal'] for t in teams]==list(range(len(teams)))
        for t in teams:
            assert 1<=t['species']<=386 and 0<=t['conditionCode']<=255
            db.execute('INSERT INTO ngc_team_lock VALUES(?,?,?,?,?,?)',(key,t['ordinal'],t['species'],t['conditionCode'],t['condition'],canon(t)))
            locks=t['locks']
            assert [n['ordinal'] for n in locks]==list(range(len(locks)))
            for n in locks:
                assert 1<=n['species']<=386 and 0<=n['nature']<=24 and 0<=n['gender']<=2 and 0<=n['ratio']<=255 and 0<=n['state']<=2
                assert n['shadow']==(n['state']!=0) and n['seen']==(n['state']==2)
                assert n['framesConsumed']==(5 if n['seen'] else 7)
                assert n['unconstrainedPid']==(n['shadow'] and n['nature']==0)
                db.execute('INSERT INTO ngc_npc_lock VALUES(?,?,?,?,?,?,?,?,?,?,?)',(key,t['ordinal'],n['ordinal'],n['species'],n['nature'],n['gender'],n['ratio'],n['state'],n['framesConsumed'],n['unconstrainedPid'],canon(n)))
        assert (fixed is not None)==(r['eReader'] is True)
        if fixed is not None:
            self_lock=teams[0]['locks'][-1]
            assert self_lock['species']==r['species']
            assert fixed['ivs']==[0]*6 and fixed['language']==1
            assert fixed['nature']==self_lock['nature'] and fixed['gender']==self_lock['gender']
            db.execute('INSERT INTO ngc_ereader_fixed VALUES(?,?,?,?,?)',(key,fixed['nature'],fixed['gender'],fixed['language'],canon(fixed['ivs'])))
    for table,count in [('ngc_team_lock','teamCount'),('ngc_npc_lock','npcCount'),('ngc_ereader_fixed','eReaderCount')]:
        assert db.execute('SELECT COUNT(*) FROM '+table).fetchone()[0]==doc[count]


def import_gamecube(db, doc, summary):
    assert doc['schemaVersion']==1
    assert doc['sourceCommit']==summary['sourceCommit'] and doc['coreAssembly']==summary['coreAssembly'], 'NGC provenance mismatch'
    revision=doc['coreRevision']
    assert len(revision)==40 and all(c in '0123456789abcdef' for c in revision)
    expected={'COLO': {'Starters','Gifts','Shadow','EReader'}, 'XD': {'Gifts','Trades','Shadow','Slots'}}
    groups={(g['game'],g['source']):g for g in doc['groups']}
    assert len(groups)==len(doc['groups'])==8
    assert set(groups)=={(game,('Encounters3Colo' if game=='COLO' else 'Encounters3XD')+'.'+member) for game,members in expected.items() for member in members}
    db.execute('CREATE TABLE ngc_source(game TEXT NOT NULL, source TEXT NOT NULL, entries INTEGER NOT NULL, templates INTEGER NOT NULL, distinct_shadow_indices INTEGER NOT NULL, raw_json TEXT NOT NULL, PRIMARY KEY(game,source))')
    db.execute('CREATE TABLE ngc_template(id TEXT PRIMARY KEY, game TEXT NOT NULL, source TEXT NOT NULL, ordinal INTEGER NOT NULL, slot INTEGER, species INTEGER NOT NULL, form INTEGER NOT NULL, location INTEGER NOT NULL, shiny_policy TEXT NOT NULL, shadow_index INTEGER, gauge INTEGER, e_reader INTEGER, raw_json TEXT NOT NULL, FOREIGN KEY(game,source) REFERENCES ngc_source(game,source))')
    db.execute('CREATE INDEX ngc_species ON ngc_template(species,form,game)')
    db.execute('CREATE INDEX ngc_shadow ON ngc_template(game,shadow_index)')
    assert len(doc['rows'])==doc['count']
    assert len({r['id'] for r in doc['rows']})==doc['count']
    for (game,source),g in groups.items():
        rs=[r for r in doc['rows'] if (r['game'],r['source'])==(game,source)]
        assert len(rs)==g['templates'] and g['entries']>0
        assert {r['ordinal'] for r in rs}==set(range(g['entries']))
        assert len({r['shadowIndex'] for r in rs if r['shadowIndex'] is not None})==g['distinctShadowIndices']
        db.execute('INSERT INTO ngc_source VALUES(?,?,?,?,?,?)',(game,source,g['entries'],g['templates'],g['distinctShadowIndices'],canon(g)))
        for r in rs:
            slot=r['slot']; ordinal=r['ordinal']; member=source.rsplit('.',1)[1]
            assert (slot is not None)==(member=='Slots')
            assert r['id']==f"{revision}:{source}:{ordinal}"+(f":{slot}" if slot is not None else '')
            assert r['originVersion']=='CXD' and 1<=r['species']<=386
            assert (r['shadowIndex'] is not None)==(member in ('Shadow','EReader'))
            if r['shadowIndex'] is not None:
                assert r['shinyPolicy']==('Random' if game=='COLO' else 'Never')
                assert r['eReader']==(member=='EReader')
            db.execute('INSERT INTO ngc_template VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?)',(r['id'],game,source,ordinal,slot,r['species'],r['form'],r['location'],r['shinyPolicy'],r['shadowIndex'],r['gauge'],r['eReader'],canon(r)))
    assert db.execute('SELECT COUNT(*) FROM ngc_template').fetchone()[0]==doc['count']
    if 'teamCount' in doc:
        import_ngc_locks(db, doc)
    db.execute('INSERT INTO metadata VALUES(?,?)',('ngcCatalog',canon({k:v for k,v in doc.items() if k!='rows'})))


def import_gen3_distributions(db, doc):
    rules=doc['distributionRules']
    assert len(rules)==18
    expected={'PCNYDistribution':set(range(12)), 'PCJPDistribution':set(range(6))}
    assert {(r['kind'],r['code']) for r in rules}=={(k,i) for k,indices in expected.items() for i in indices}
    db.execute('CREATE TABLE gen3_distribution(kind TEXT NOT NULL, code INTEGER NOT NULL, name TEXT NOT NULL, tid_min INTEGER NOT NULL, tid_max INTEGER NOT NULL, sid16 INTEGER NOT NULL, tid_rule TEXT NOT NULL, raw_json TEXT NOT NULL, PRIMARY KEY(kind,code))')
    db.execute('CREATE TABLE gen3_distribution_ot(kind TEXT NOT NULL, code INTEGER NOT NULL, ot TEXT NOT NULL, generated INTEGER NOT NULL, PRIMARY KEY(kind,code,ot), FOREIGN KEY(kind,code) REFERENCES gen3_distribution(kind,code))')
    for r in rules:
        kind,code=r['kind'],r['code']
        accepted,generated=r['acceptedNames'],r['generatedNames']
        assert accepted and generated and len(set(accepted))==len(accepted) and len(set(generated))==len(generated)
        assert set(generated)<=set(accepted) and r['sid16']==0
        if kind=='PCNYDistribution':
            assert (r['tidMin'],r['tidMax'],r['tidRule'])==(1,2999,'InclusiveRange')
            assert set(accepted)<={'PCNYb','PCNYc','PCNYd'}
        else:
            assert r['tidMin']==r['tidMax'] and r['tidRule']=='Fixed'
            assert set(accepted)==set(generated)
        db.execute('INSERT INTO gen3_distribution VALUES(?,?,?,?,?,?,?,?)',(kind,code,r['name'],r['tidMin'],r['tidMax'],r['sid16'],r['tidRule'],canon(r)))
        db.executemany('INSERT INTO gen3_distribution_ot VALUES(?,?,?,?)',[(kind,code,ot,ot in generated) for ot in accepted])
    missing=db.execute('SELECT g.id FROM gen3_gift g LEFT JOIN gen3_distribution d ON g.identity_kind=d.kind AND g.distribution_code=d.code WHERE g.identity_kind IN (\'PCNYDistribution\',\'PCJPDistribution\') AND d.code IS NULL').fetchall()
    assert not missing, 'Missing distribution rule'
    db.execute('CREATE VIEW gen3_distribution_gift AS SELECT g.id,g.species,g.version,g.method,d.kind,d.code,d.name,d.tid_min,d.tid_max,d.sid16,o.ot,o.generated FROM gen3_gift g JOIN gen3_distribution d ON g.identity_kind=d.kind AND g.distribution_code=d.code JOIN gen3_distribution_ot o ON o.kind=d.kind AND o.code=d.code')


def import_gen3_rng(db, doc):
    rules={r['name']:r for r in doc['specialRng']}
    assert len(rules)==len(doc['specialRng'])==4 and set(rules)=={'WISHMKR','MYSTRY','PCJP5','CHANNEL'}
    db.execute('CREATE TABLE gen3_rng_audit(name TEXT PRIMARY KEY, scope TEXT NOT NULL, raw_json TEXT NOT NULL)')
    db.execute('CREATE TABLE gen3_wishmkr_shiny(seed INTEGER PRIMARY KEY, pid INTEGER NOT NULL, iv32 INTEGER NOT NULL, nature INTEGER NOT NULL UNIQUE, held_item INTEGER NOT NULL, native_lookup_seed INTEGER NOT NULL, lookup_matches INTEGER NOT NULL)')
    db.execute('CREATE TABLE gen3_mystry_position(root INTEGER NOT NULL, root_index INTEGER NOT NULL, sibling INTEGER NOT NULL, seed INTEGER NOT NULL, released INTEGER NOT NULL, reverse_matches INTEGER NOT NULL, accepted INTEGER NOT NULL, PRIMARY KEY(root,sibling))')
    db.execute('CREATE TABLE gen3_pcjp5_bucket(species INTEGER NOT NULL, wish INTEGER NOT NULL, shiny INTEGER NOT NULL, count INTEGER NOT NULL, PRIMARY KEY(species,wish,shiny))')
    db.execute('CREATE TABLE gen3_channel_pattern(pattern TEXT PRIMARY KEY, count INTEGER NOT NULL)')
    for name,r in rules.items():
        db.execute('INSERT INTO gen3_rng_audit VALUES(?,?,?)',(name,r['scope'],canon(r)))
    w=rules['WISHMKR']; rows=w['shinySeeds']
    assert w['checkedSeeds']==65536 and len(rows)==9 and w['natureLookupMismatches']==2
    assert {(r['seed'],r['nativeLookupSeed'],r['nature']) for r in rows if not r['lookupMatches']}=={(0x3D60,0x7360,10),(0x7360,0x3D60,12)}
    for r in rows:
        assert 0<=r['seed']<=65535 and 0<=r['pid']<=0xffffffff and 0<=r['iv32']<=0xffffffff
        assert ((r['pid']>>16)^(r['pid']&65535)^20043)<8
        assert r['nature']==r['pid']%25 and r['heldItem'] in (169,170)
        assert r['lookupMatches']==(r['seed']==r['nativeLookupSeed'])
        db.execute('INSERT INTO gen3_wishmkr_shiny VALUES(?,?,?,?,?,?,?)',(r['seed'],r['pid'],r['iv32'],r['nature'],r['heldItem'],r['nativeLookupSeed'],r['lookupMatches']))
    m=rules['MYSTRY']; rows=m['positions']
    assert m['checkedRoots']==65536 and m['roots']==86 and len(rows)==430
    assert len({r['root'] for r in rows})==86 and len({r['rootIndex'] for r in rows})==86
    for r in rows:
        assert r['accepted']==(r['released'] and r['reverseMatches'])
        assert 0<=r['root']<=65535 and 0<=r['seed']<=0xffffffff and 0<=r['sibling']<5
        assert r['released']==(r['root']!=0x6065 or r['sibling']==2)
        db.execute('INSERT INTO gen3_mystry_position VALUES(?,?,?,?,?,?,?)',(r['root'],r['rootIndex'],r['sibling'],r['seed'],r['released'],r['reverseMatches'],r['accepted']))
    assert sum(r['accepted'] for r in rows)==m['accepted']
    assert all(n==5 for _,n in db.execute('SELECT root,COUNT(*) FROM gen3_mystry_position GROUP BY root'))
    p=rules['PCJP5']; rows=p['buckets']
    assert p['checkedSeeds']==65536 and len(rows)==10 and sum(r['count'] for r in rows)==65536
    assert {(r['species'],r['wish'],r['shiny']) for r in rows}=={(species,wish,shiny) for species in (172,371,359,280) for wish in (False,True) for shiny in ((False,True) if species==172 else (False,))}
    for r in rows:
        assert r['count']>0
        db.execute('INSERT INTO gen3_pcjp5_bucket VALUES(?,?,?,?)',(r['species'],r['wish'],r['shiny'],r['count']))
    c=rules['CHANNEL']
    assert c['checkedOrigins']==65536 and sum(c['patterns'].values())==65536
    assert set(c['patterns'])<={'BothFail','FirstPass','SecondPass'}
    for pattern,count in c['patterns'].items():
        assert count>0
        db.execute('INSERT INTO gen3_channel_pattern VALUES(?,?)',(pattern,count))


def import_wishmkr_witnesses(db, doc, gen3, summary):
    assert doc['schemaVersion']==1 and doc['sourceCommit']==summary['sourceCommit']
    assert doc['coreRevision']==gen3['coreRevision'], 'Mixed witness Core revisions'
    template=doc['templateId']
    gift=db.execute('SELECT species,ot,tid16,sid16,method FROM gen3_gift WHERE id=?',(template,)).fetchone()
    assert gift==(385,'WISHMKR',20043,0,'BACD_R')
    assert doc['count']==doc['validCount']==doc['negativeCount']==len(doc['rows'])==9
    assert {r['seed'] for r in doc['rows']}=={r[0] for r in db.execute('SELECT seed FROM gen3_wishmkr_shiny')}
    db.execute('CREATE TABLE gen3_wishmkr_witness(template_id TEXT NOT NULL REFERENCES gen3_gift(id), seed INTEGER NOT NULL REFERENCES gen3_wishmkr_shiny(seed), pid INTEGER NOT NULL, iv32 INTEGER NOT NULL, nature INTEGER NOT NULL, held_item INTEGER NOT NULL, valid INTEGER NOT NULL, exact_template INTEGER NOT NULL, negative_accepted INTEGER NOT NULL, report TEXT NOT NULL, negative_report TEXT NOT NULL, raw_json TEXT NOT NULL, PRIMARY KEY(template_id,seed))')
    for r in doc['rows']:
        assert r['templateId']==template and r['species']==385
        assert (r['originalTrainerName'],r['tiD16'],r['siD16'])==('WISHMKR',20043,0)
        assert r['valid'] is True and r['exactTemplate'] is True and r['negativeAccepted'] is False
        assert r['actualEncounter']=='EncounterGift3' and r['report'] and r['negativeReport']
        expected=db.execute('SELECT pid,iv32,nature,held_item FROM gen3_wishmkr_shiny WHERE seed=?',(r['seed'],)).fetchone()
        assert expected==(r['pid'],r['iV32'],r['nature'],r['heldItem']), 'Witness differs from native seed audit'
        db.execute('INSERT INTO gen3_wishmkr_witness VALUES(?,?,?,?,?,?,?,?,?,?,?,?)',(template,r['seed'],*expected,1,1,0,r['report'],r['negativeReport'],canon(r)))
    assert db.execute('SELECT COUNT(*) FROM gen3_wishmkr_witness').fetchone()[0]==9
    db.execute('INSERT INTO metadata VALUES(?,?)',('wishmkrWitnessCatalog',canon({k:v for k,v in doc.items() if k!='rows'})))


def import_mystry_witnesses(db, doc, gen3, summary):
    assert doc['schemaVersion']==1 and doc['sourceCommit']==summary['sourceCommit']
    assert doc['coreRevision']==gen3['coreRevision'], 'Mixed MYSTRY Core revisions'
    template=doc['templateId']
    gift=db.execute('SELECT species,ot,tid16,sid16,method FROM gen3_gift WHERE id=?',(template,)).fetchone()
    assert gift==(151,'MYSTRY',6930,0,'BACD_M')
    assert doc['count']==len(doc['rows'])==430
    assert doc['acceptedPositions']==doc['positivePass']==426
    assert doc['excludedPositions']==doc['negativePass']==4
    db.execute('CREATE TABLE gen3_mystry_witness(template_id TEXT NOT NULL REFERENCES gen3_gift(id), root INTEGER NOT NULL, sibling INTEGER NOT NULL, seed INTEGER NOT NULL, pid INTEGER NOT NULL, iv32 INTEGER NOT NULL, nature INTEGER NOT NULL, ot_gender INTEGER NOT NULL, expected INTEGER NOT NULL, accepted INTEGER NOT NULL, valid INTEGER NOT NULL, exact_template INTEGER NOT NULL, correlation TEXT NOT NULL, raw_json TEXT NOT NULL, PRIMARY KEY(template_id,root,sibling), FOREIGN KEY(root,sibling) REFERENCES gen3_mystry_position(root,sibling))')
    positions={(r[0],r[1]):r[2:] for r in db.execute('SELECT root,sibling,root_index,seed,accepted FROM gen3_mystry_position')}
    assert len(positions)==430
    assert {(r['root'],r['sibling']) for r in doc['rows']}==set(positions)
    for r in doc['rows']:
        assert r['templateId']==template
        root,sibling=r['root'],r['sibling']
        assert positions[root,sibling]==(r['rootIndex'],r['seed'],r['expected'])
        assert r['accepted']==r['expected']
        assert r['shiny'] is False and r['nature']==r['pid']%25
        assert 0<=r['pid']<=0xffffffff and 0<=r['iv32']<=0xffffffff
        assert ((r['pid']>>16)^(r['pid']&65535)^6930)>=8
        # Independent LCRNG replay for the regular PID/IV and RandD3 gender.
        state=r['seed']
        values=[]
        for _ in range(5):
            state=(state*0x41c64e6d+0x6073)&0xffffffff
            values.append(state>>16)
        assert r['pid']==((values[0]<<16)|values[1])
        assert (r['iv32']&0x3fffffff)==((values[2]&0x7fff)|((values[3]&0x7fff)<<15))
        assert r['otGender']==((values[4]//3)&1)
        if r['expected']:
            assert r['valid'] is True and r['exactTemplate'] is True and r['correlation']=='Match'
            assert r['actualEncounter']=='EncounterGift3'
        else:
            assert r['correlation']!='Match'
        assert r['report']
        db.execute('INSERT INTO gen3_mystry_witness VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?)',
            (template,root,sibling,r['seed'],r['pid'],r['iv32'],r['nature'],r['otGender'],r['expected'],r['accepted'],r['valid'],r['exactTemplate'],r['correlation'],canon(r)))
    assert db.execute('SELECT COUNT(*),SUM(accepted) FROM gen3_mystry_witness').fetchone()==(430,426)
    db.execute('INSERT INTO metadata VALUES(?,?)',('mystryWitnessCatalog',canon({k:v for k,v in doc.items() if k!='rows'})))


def channel_next(seed):
    return (seed*0x343fd+0x269ec3)&0xffffffff


def channel_forward(seed):
    seen=0
    # Bound malformed-input replay; the native routine uses an unbounded menu loop.
    for _ in range(65536):
        seed=channel_next(seed)
        seen|=1<<(seed>>30)
        if seen&14==14:
            break
    else:
        raise AssertionError('CHANNEL menu replay exceeded bound')
    for _ in range(4):
        seed=channel_next(seed)
    seed=channel_next(seed)
    if seed>>16<=0x4000:
        return channel_next(seed),'FirstPass'
    seed=channel_next(seed)
    if seed>>16<=0x547a:
        return channel_next(seed),'SecondPass'
    return channel_next(channel_next(seed)),'BothFail'


def import_channel_witnesses(db, doc, gen3, summary):
    assert doc['schemaVersion']==1 and doc['sourceCommit']==summary['sourceCommit']
    assert doc['coreRevision']==gen3['coreRevision']
    template=doc['templateId']
    assert db.execute('SELECT species,ot,tid16,method FROM gen3_gift WHERE id=?',(template,)).fetchone()==(385,'CHANNEL',40122,'Channel')
    assert doc['count']==doc['positivePass']==doc['negativePass']==len(doc['rows'])==24
    assert doc['perBucket']==4 and 0<doc['scanned']<=doc['maxOrigins']==1048576
    patterns={'BothFail','FirstPass','SecondPass'}
    buckets={(r['pattern'],r['shiny']):r['count'] for r in doc['buckets']}
    assert len(doc['buckets'])==6 and buckets=={(p,b):4 for p in patterns for b in (False,True)}
    assert len({r['seed'] for r in doc['rows']})==24
    db.execute('CREATE TABLE gen3_channel_witness(template_id TEXT NOT NULL REFERENCES gen3_gift(id), seed INTEGER NOT NULL, origin INTEGER NOT NULL, recovered_origin INTEGER NOT NULL, pattern TEXT NOT NULL REFERENCES gen3_channel_pattern(pattern), shiny INTEGER NOT NULL, pid INTEGER NOT NULL, iv32 INTEGER NOT NULL, nature INTEGER NOT NULL, tid16 INTEGER NOT NULL, sid16 INTEGER NOT NULL, ot_gender INTEGER NOT NULL, version TEXT NOT NULL, held_item INTEGER NOT NULL, valid INTEGER NOT NULL, exact_template INTEGER NOT NULL, negative_accepted INTEGER NOT NULL, raw_json TEXT NOT NULL, PRIMARY KEY(template_id,seed))')
    db.execute('CREATE TABLE gen3_channel_invalid_seed(template_id TEXT NOT NULL REFERENCES gen3_gift(id), seed INTEGER NOT NULL, observed_seed INTEGER NOT NULL, observed_method TEXT NOT NULL, valid INTEGER NOT NULL, exact_template INTEGER NOT NULL, raw_json TEXT NOT NULL, PRIMARY KEY(template_id,seed))')
    for r in doc['rows']:
        assert r['templateId']==template and r['pattern'] in patterns
        assert all(0<=r[k]<=0xffffffff for k in ('seed','origin','recoveredOrigin','pid','iv32','observedSeed'))
        assert channel_forward(r['origin'])[0]==r['seed']
        assert channel_forward(r['recoveredOrigin'])==(r['seed'],r['pattern'])
        state=r['seed']; values=[]
        for _ in range(12):
            state=channel_next(state)
            values.append(state>>16)
        sid,a,b,item,version,gender=values[:6]
        pid=(a<<16)|b
        if (0 if b>7 else 1)!=(a^sid^40122):
            pid^=0x80000000
        iv32=sum((v>>11)<<(5*i) for i,v in enumerate(values[6:]))
        assert (r['pid'],r['iv32'],r['tid16'],r['sid16'],r['heldItem'],r['version'],r['otGender'])==(pid,iv32,40122,sid,169+(item>>15),'R' if version>>15 else 'S',gender>>15)
        assert r['nature']==pid%25 and r['shiny']==(((pid>>16)^(pid&65535)^sid^40122)<8)
        assert r['valid'] is True and r['exactTemplate'] is True and r['accepted'] is True and r['negativeAccepted'] is False
        assert r['correlation']=='Match' and r['report'] and r['negativeReport']
        db.execute('INSERT INTO gen3_channel_witness VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)',(template,r['seed'],r['origin'],r['recoveredOrigin'],r['pattern'],r['shiny'],pid,iv32,r['nature'],40122,sid,r['otGender'],r['version'],r['heldItem'],1,1,0,canon(r)))
    assert {(p,bool(shiny)):n for p,shiny,n in db.execute('SELECT pattern,shiny,COUNT(*) FROM gen3_channel_witness GROUP BY pattern,shiny')}==buckets
    assert len(doc['invalidSeeds'])==16 and len({r['seed'] for r in doc['invalidSeeds']})==16
    for r in doc['invalidSeeds']:
        assert r['possible'] is False and r['report']
        # Invalid seed alone is not a universal assertion about all candidate seeds.
        db.execute('INSERT INTO gen3_channel_invalid_seed VALUES(?,?,?,?,?,?,?)',(template,r['seed'],r['observedSeed'],r['observedMethod'],r['valid'],r['exactTemplate'],canon(r)))
    db.execute('INSERT INTO metadata VALUES(?,?)',('channelWitnessCatalog',canon({k:v for k,v in doc.items() if k not in ('rows','invalidSeeds')})))


def import_channel_transfer(db, doc, gen3, summary):
    assert doc['schemaVersion']==1 and doc['sourceCommit']==summary['sourceCommit']
    assert doc['coreRevision']==gen3['coreRevision'] and doc['scope']
    template=doc['templateId']
    witnesses={seed:json.loads(raw) for seed,raw in db.execute('SELECT seed,raw_json FROM gen3_channel_witness WHERE template_id=?',(template,))}
    assert len(witnesses)==doc['sourceCount']==24
    states=doc['transferRows']; projections=doc['projectionRows']
    targets={'PB7','PK8','PB8','PA8','PK9','PA9'}
    assert len(states)==doc['transferCount']==120
    assert len(projections)==doc['projectionCount']==144
    assert {(r['seed'],r['format']) for r in states}=={(seed,f) for seed in witnesses for f in range(3,8)}
    assert {(r['seed'],r['destination']) for r in projections}=={(seed,t) for seed in witnesses for t in targets}
    db.execute("""CREATE TABLE gen3_channel_transfer_state(template_id TEXT NOT NULL,seed INTEGER NOT NULL,format INTEGER NOT NULL CHECK(format BETWEEN 3 AND 7),core_identity INTEGER NOT NULL,valid INTEGER NOT NULL,exact_template INTEGER NOT NULL,accepted INTEGER NOT NULL,observed_method TEXT NOT NULL,derived_method TEXT NOT NULL,raw_json TEXT NOT NULL,PRIMARY KEY(template_id,seed,format),FOREIGN KEY(template_id,seed) REFERENCES gen3_channel_witness(template_id,seed))""")
    db.execute("""CREATE TABLE gen3_channel_modern_projection(template_id TEXT NOT NULL,seed INTEGER NOT NULL,destination TEXT NOT NULL,converted INTEGER NOT NULL,core_identity INTEGER,valid INTEGER,exact_template INTEGER,tracker INTEGER CHECK(tracker IS NULL OR tracker=0),status TEXT NOT NULL,raw_json TEXT NOT NULL,PRIMARY KEY(template_id,seed,destination),FOREIGN KEY(template_id,seed) REFERENCES gen3_channel_witness(template_id,seed))""")
    native={}
    for r in states:
        seed,f=r['seed'],r['format']; w=witnesses[seed]
        assert r['pattern']==w['pattern'] and r['report']
        assert all(type(r[k]) is bool for k in ('coreIdentity','valid','exactTemplate','accepted'))
        assert r['accepted']==(r['coreIdentity'] and r['valid'] and r['exactTemplate'])
        if f==3:
            assert r['accepted'] and all(r[k]==w[k] for k in ('pid','tid16','sid16','shiny','nature','otGender','version','heldItem'))
            assert r['ot']=='CHANNEL'
        if r['coreIdentity']:
            xor=(w['pid']>>16)^(w['pid']&65535)^w['tid16']^w['sid16']
            expected_pid=w['pid']^(0x80000000 if f>=6 and 8<=xor<16 else 0)
            assert r['pid']==expected_pid
            assert all(r[k]==w[k] for k in ('tid16','sid16','shiny','nature'))
            if f>=6:
                assert r['ec']==w['pid']
        native[seed,f]=r
        db.execute('INSERT INTO gen3_channel_transfer_state VALUES(?,?,?,?,?,?,?,?,?,?)',(template,seed,f,r['coreIdentity'],r['valid'],r['exactTemplate'],r['accepted'],r['observedMethod'],r['derivedMethod'],canon(r)))
    for r in projections:
        seed,target=r['seed'],r['destination']; w=witnesses[seed]
        assert r['pattern']==w['pattern'] and type(r['converted']) is bool
        if not r['converted']:
            assert r['status']=='NoNativeProjection'
            status=r['status']
        else:
            assert r['status']=='OfflineProjection' and r.get('tracker') in (None,0) and r['report']
            assert all(type(r[k]) is bool for k in ('coreIdentity','valid','exactTemplate'))
            if r['coreIdentity']:
                assert all(r[k]==native[seed,7][k] for k in ('pid','ec','tid16','sid16','shiny','nature'))
            status=('IdentityChanged' if not r['coreIdentity'] else 'InvalidProjection' if not r['valid'] else 'ValidExact' if r['exactTemplate'] else 'ValidDifferentTemplate')
        db.execute('INSERT INTO gen3_channel_modern_projection VALUES(?,?,?,?,?,?,?,?,?,?)',(template,seed,target,r['converted'],r.get('coreIdentity'),r.get('valid'),r.get('exactTemplate'),r.get('tracker'),status,canon(r)))
    db.execute("CREATE VIEW gen3_channel_transfer_coverage AS SELECT format,COUNT(*) AS attempted,SUM(core_identity) AS identity_preserved,SUM(valid) AS valid,SUM(exact_template) AS exact_template,SUM(accepted) AS accepted FROM gen3_channel_transfer_state GROUP BY format")
    db.execute("CREATE VIEW gen3_channel_modern_coverage AS SELECT destination,COUNT(*) AS attempted,SUM(converted) AS converted,SUM(core_identity=1) AS identity_preserved,SUM(status='ValidExact') AS valid_exact,SUM(status='ValidDifferentTemplate') AS valid_different,SUM(status='InvalidProjection') AS invalid_projection,SUM(status='IdentityChanged') AS identity_changed,SUM(status='NoNativeProjection') AS no_projection FROM gen3_channel_modern_projection GROUP BY destination")
    db.execute('INSERT INTO metadata VALUES(?,?)',('gen3ChannelTransferCatalog',canon({k:v for k,v in doc.items() if k not in ('transferRows','projectionRows')})))
    print('CT-038N11E21 CHANNEL states=120 modern attempts=144')
    print('CHANNEL transfer coverage:',db.execute('SELECT * FROM gen3_channel_transfer_coverage ORDER BY format').fetchall())
    print('CHANNEL modern coverage:',db.execute('SELECT * FROM gen3_channel_modern_coverage ORDER BY destination').fetchall())


def pcjp5_next(seed):
    return (seed*0x41c64e6d+0x6073)&0xffffffff


def pcjp5_table(seed):
    a=pcjp5_next(seed); b=pcjp5_next(a)
    high=a>>16; low=b>>16
    first=((high<<2)&65535)+high
    second=(low<<1)+(first>>16)
    second+=high+(second>>16)
    weight=(1000*(second&65535))>>16
    return ((172,371,359,280)[weight//250],bool((weight//125)&1),weight<250 and weight%125>=100),b


def import_pcjp5_witnesses(db, doc, gen3, summary):
    assert doc['schemaVersion']==1 and doc['sourceCommit']==summary['sourceCommit']
    assert doc['coreRevision']==gen3['coreRevision']
    assert doc['count']==len(doc['rows'])==80 and doc['perTemplate']==4
    assert all(doc[k]==40 for k in ('eggPass','hatchPass','eggCorrelationPass','hatchCorrelationPass','restoredEggFlags'))
    native_buckets={(s,bool(w),bool(h)):n for s,w,h,n in db.execute('SELECT species,wish,shiny,count FROM gen3_pcjp5_bucket')}
    replay_buckets={}
    for seed in range(65536):
        key,_=pcjp5_table(seed)
        replay_buckets[key]=replay_buckets.get(key,0)+1
    assert len(native_buckets)==10 and replay_buckets==native_buckets
    templates={r['id']:r for r in gen3['rows'] if r['isEgg'] and r['method'] in ('BACD_TA','BACD_TS')}
    assert len(templates)==10
    assert len(doc['summaries'])==10 and {r['templateId'] for r in doc['summaries']}==set(templates)
    for r in doc['summaries']:
        assert all(r[k]==4 for k in ('selected','eggValid','hatchValid','eggCorrelated','hatchCorrelated'))
    db.execute('CREATE TABLE gen3_pcjp5_witness(template_id TEXT NOT NULL REFERENCES gen3_gift(id), table_seed INTEGER NOT NULL, stage TEXT NOT NULL, pidiv_seed INTEGER NOT NULL, species INTEGER NOT NULL, wish INTEGER NOT NULL, shiny INTEGER NOT NULL, pid INTEGER NOT NULL, iv32 INTEGER NOT NULL, nature INTEGER NOT NULL, tid16 INTEGER NOT NULL, sid16 INTEGER NOT NULL, ot TEXT NOT NULL, language INTEGER NOT NULL, met_location INTEGER NOT NULL, is_egg INTEGER NOT NULL, valid INTEGER NOT NULL, exact_template INTEGER NOT NULL, correlation TEXT NOT NULL, raw_json TEXT NOT NULL, PRIMARY KEY(template_id,table_seed,stage), FOREIGN KEY(species,wish,shiny) REFERENCES gen3_pcjp5_bucket(species,wish,shiny))')
    pairs={}
    for r in doc['rows']:
        t=templates[r['templateId']]
        assert 0<=r['tableSeed']<=65535
        key,seed=pcjp5_table(r['tableSeed'])
        assert key==(r['species'],r['wish'],r['shiny']) and seed==r['pidivSeed']
        assert t['species']==r['species'] and r['moves']==t['moves'] and r['wish']==(273 in t['moves'])
        assert r['shiny']==(t['method']=='BACD_TS')==r['actualShiny']
        assert r['stage'] in ('Unhatched','NativeHatchedProjection')
        egg=r['stage']=='Unhatched'
        assert r['isEgg']==r['flagIsEgg']==bool(r['iv32']&0x40000000)==egg
        assert r['eggFlagAfterRng'] is (False if egg else None)
        assert r['valid'] is True and r['exactTemplate'] is True and r['accepted'] is True
        assert r['correlation']=='Match' and r['actualEncounter']=='EncounterGift3' and r['report']
        assert 0<=r['tid16']<=65535 and 0<=r['sid16']<=65535
        assert 0<=r['pid']<=0xffffffff and 0<=r['iv32']<=0xffffffff
        values=[]
        for _ in range(5):
            seed=pcjp5_next(seed); values.append(seed>>16)
        xor=r['tid16']^r['sid16']
        pid=(values[0]<<16)|values[1]; offset=2
        if r['shiny']:
            pid=(values[0]<<16)|((xor^values[0])&0xfff8)|(values[2]&7)
            offset=3
        elif (values[0]^values[1]^xor)<8:
            pid=(pid+8)&0xfffffff8
        iv=(values[offset]&32767)|((values[offset+1]&32767)<<15)
        assert r['pid']==pid and (r['iv32']&0x3fffffff)==iv
        assert r['nature']==pid%25 and r['shiny']==(((pid>>16)^(pid&65535)^xor)<8)
        if egg:
            assert r['ot']==t['identity']['ot'] and r['otGender']==0 and r['language']==1 and r['metLocation']==255
        pairs.setdefault((r['templateId'],r['tableSeed']),[]).append(r)
        db.execute('INSERT INTO gen3_pcjp5_witness VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)',(r['templateId'],r['tableSeed'],r['stage'],r['pidivSeed'],r['species'],r['wish'],r['shiny'],pid,r['iv32'],r['nature'],r['tid16'],r['sid16'],r['ot'],r['language'],r['metLocation'],egg,1,1,r['correlation'],canon(r)))
    assert len(pairs)==40
    for rs in pairs.values():
        assert len(rs)==2 and {r['stage'] for r in rs}=={'Unhatched','NativeHatchedProjection'}
        assert (rs[0]['iv32']&0x3fffffff)==(rs[1]['iv32']&0x3fffffff)
    assert all(n==8 for _,n in db.execute('SELECT template_id,COUNT(*) FROM gen3_pcjp5_witness GROUP BY template_id'))
    db.execute('CREATE VIEW gen3_pcjp5_projection_pair AS SELECT e.template_id,e.table_seed,e.pidiv_seed,e.species,e.wish,e.shiny,e.pid AS egg_pid,h.pid AS projected_pid,(e.pid=h.pid) AS same_pid,e.iv32&1073741823 AS iv30,e.ot AS egg_ot,h.ot AS projected_ot FROM gen3_pcjp5_witness e JOIN gen3_pcjp5_witness h ON e.template_id=h.template_id AND e.table_seed=h.table_seed WHERE e.stage=\'Unhatched\' AND h.stage=\'NativeHatchedProjection\'')
    assert db.execute('SELECT COUNT(*) FROM gen3_pcjp5_projection_pair').fetchone()==(40,)
    db.execute('INSERT INTO metadata VALUES(?,?)',('pcjp5WitnessCatalog',canon({k:v for k,v in doc.items() if k!='rows'})))


def import_gen3_transfer_witnesses(db, doc, gen3, summary):
    assert doc['schemaVersion']==1 and doc['sourceCommit']==summary['sourceCommit']
    assert doc['coreRevision']==gen3['coreRevision']
    assert doc['cases']==105 and doc['count']==doc['pass']==len(doc['rows'])==525
    db.execute('CREATE TABLE gen3_transfer_case(case_id INTEGER PRIMARY KEY, template_id TEXT NOT NULL REFERENCES gen3_gift(id), family TEXT NOT NULL, seed INTEGER NOT NULL, source_pid INTEGER NOT NULL, source_tid16 INTEGER NOT NULL, source_sid16 INTEGER NOT NULL, bit_flip INTEGER NOT NULL)')
    db.execute('CREATE TABLE gen3_transfer_state(case_id INTEGER NOT NULL REFERENCES gen3_transfer_case(case_id), format INTEGER NOT NULL, pid INTEGER NOT NULL, ec INTEGER NOT NULL, tid16 INTEGER NOT NULL, sid16 INTEGER NOT NULL, shiny INTEGER NOT NULL, nature INTEGER NOT NULL, met_location INTEGER NOT NULL, met_level INTEGER NOT NULL, held_item INTEGER NOT NULL, valid INTEGER NOT NULL, exact_template INTEGER NOT NULL, raw_json TEXT NOT NULL, PRIMARY KEY(case_id,format))')
    groups={}
    for r in doc['rows']:
        groups.setdefault(r['caseId'],[]).append(r)
    assert set(groups)==set(range(105))
    families={}
    source_templates={}
    for case,rows in sorted(groups.items()):
        assert len(rows)==5 and {r['format'] for r in rows}==set(range(3,8))
        base=next(r for r in rows if r['format']==3)
        template=base['templateId']; family=base['family']; seed=base['seed']
        gift=db.execute('SELECT species,ot,method FROM gen3_gift WHERE id=?',(template,)).fetchone()
        assert gift and gift[0]==base['species']
        pid=base['pid']; tid=base['tid16']; sid=base['sid16']
        assert 0<=pid<=0xffffffff and 0<=tid<=65535 and 0<=sid<=65535
        xor=(pid>>16)^(pid&65535)^tid^sid
        flip=8<=xor<16
        target_pid=pid^0x80000000 if flip else pid
        assert base['shiny']==(xor<8) and base['nature']==pid%25
        if family=='WISHMKR':
            assert gift==(385,'WISHMKR','BACD_R')
            w=db.execute('SELECT pid,iv32,nature,held_item FROM gen3_wishmkr_witness WHERE template_id=? AND seed=?',(template,seed)).fetchone()
            assert w and w[0]==pid and w[2]==base['nature'] and w[3]==base['heldItem']
        elif family=='MYSTRY':
            assert gift==(151,'MYSTRY','BACD_M')
            matches=db.execute('SELECT pid,iv32,nature,ot_gender FROM gen3_mystry_witness WHERE template_id=? AND seed=? AND accepted=1',(template,seed)).fetchall()
            assert len(matches)==1
            w=matches[0]
            assert w[0]==pid and w[2]==base['nature'] and w[3]==base['otGender']
        elif family=='PCJP5HatchedProjection':
            assert gift[2] in ('BACD_TA','BACD_TS')
            matches=db.execute("SELECT pid,iv32,nature,tid16,sid16 FROM gen3_pcjp5_witness WHERE template_id=? AND pidiv_seed=? AND stage='NativeHatchedProjection'",(template,seed)).fetchall()
            assert len(matches)==1
            w=matches[0]
            # TID/SID can vary between independently generated trainer contexts.
            # IVs and source table seed must still agree.
        else:
            raise AssertionError('Unexpected transfer family '+family)
        assert len(base['ivs'])==6 and all(0<=iv<=31 for iv in base['ivs'])
        assert sum(iv<<(5*i) for i,iv in enumerate(base['ivs']))==(w[1]&0x3fffffff)
        assert (template,seed) not in source_templates
        source_templates[template,seed]=case
        families[family]=families.get(family,0)+1
        db.execute('INSERT INTO gen3_transfer_case VALUES(?,?,?,?,?,?,?,?)',(case,template,family,seed,pid,tid,sid,flip))
        for r in rows:
            assert all(r[k]==base[k] for k in ('family','templateId','seed','species','tid16','sid16','shiny','nature','ivs'))
            g=r['format']
            assert r['pid']==(target_pid if g>=6 else pid)
            if g>=6:
                assert r['ec']==pid
            assert r['valid'] is True and r['exactTemplate'] is True and r['accepted'] is True and r['report']
            assert len(r['moves'])==4
            db.execute('INSERT INTO gen3_transfer_state VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?)',(case,g,r['pid'],r['ec'],tid,sid,r['shiny'],r['nature'],r['metLocation'],r['metLevel'],r['heldItem'],1,1,canon(r)))
    assert families=={'WISHMKR':9,'MYSTRY':86,'PCJP5HatchedProjection':10}
    assert db.execute('SELECT COUNT(*) FROM gen3_transfer_state').fetchone()==(525,)
    db.execute("CREATE VIEW gen3_transfer_coverage AS SELECT c.family,s.format,COUNT(*) AS states,SUM(s.valid AND s.exact_template) AS accepted,SUM(c.bit_flip) AS pid_flip_cases FROM gen3_transfer_case c JOIN gen3_transfer_state s USING(case_id) GROUP BY c.family,s.format")
    db.execute('INSERT INTO metadata VALUES(?,?)',('gen3TransferCatalog',canon({k:v for k,v in doc.items() if k!='rows'})))


def import_gen3_modern_projections(db, doc, gen3, summary):
    assert doc['schemaVersion']==1 and doc['sourceCommit']==summary['sourceCommit']
    assert doc['coreRevision']==gen3['coreRevision']
    assert doc['cases']==105 and doc['attempted']==len(doc['rows'])==630
    targets={'PB7','PK8','PB8','PA8','PK9','PA9'}
    expected_cases=set(range(105))
    assert {(r['caseId'],r['destination']) for r in doc['rows']}=={(c,t) for c in expected_cases for t in targets}
    db.execute('CREATE TABLE gen3_modern_projection(case_id INTEGER NOT NULL REFERENCES gen3_transfer_case(case_id), destination TEXT NOT NULL, converted INTEGER NOT NULL, valid INTEGER, exact_template INTEGER, identity_preserved INTEGER, tracker INTEGER CHECK(tracker IS NULL OR tracker=0), move_changed INTEGER, status TEXT NOT NULL, raw_json TEXT NOT NULL, PRIMARY KEY(case_id,destination))')
    db.execute('CREATE TABLE gen3_modern_ribbon_delta(case_id INTEGER NOT NULL,destination TEXT NOT NULL,property TEXT NOT NULL,before_json TEXT,after_json TEXT,change_type TEXT NOT NULL,PRIMARY KEY(case_id,destination,property),FOREIGN KEY(case_id,destination) REFERENCES gen3_modern_projection(case_id,destination))')
    converted=valid_exact=identity=0
    for r in doc['rows']:
        case=r['caseId']; target=r['destination']
        c=db.execute('SELECT template_id,family,seed FROM gen3_transfer_case WHERE case_id=?',(case,)).fetchone()
        assert c==(r['templateId'],r['family'],r['seed'])
        row=db.execute('SELECT raw_json FROM gen3_transfer_state WHERE case_id=? AND format=7',(case,)).fetchone()
        assert row
        base=json.loads(row[0])
        assert base['species']==r['species']
        if not r['converted']:
            assert r['status']=='NoNativeProjection'
            db.execute('INSERT INTO gen3_modern_projection VALUES(?,?,?,?,?,?,?,?,?,?)',(case,target,0,None,None,None,None,None,'NoNativeProjection',canon(r)))
            continue
        converted+=1
        assert r['status']=='OfflineProjection' and r['actualType']==target
        assert r['tracker'] in (None,0)
        assert all(r[k]==base[k] for k in ('pid','ec','tid16','sid16','shiny','nature'))
        assert r['identity'] is True
        identity+=1
        assert r['movesBefore']==base['moves'] and len(r['movesAfter'])==4
        assert r['heldItemBefore']==base['heldItem'] and r['metBefore']==base['metLocation']
        assert r['report']
        if r['valid'] and r['exactTemplate']:
            valid_exact+=1
            status='ValidExact'
        elif r['valid']:
            status='ValidDifferentTemplate'
        else:
            status='InvalidProjection'
        db.execute('INSERT INTO gen3_modern_projection VALUES(?,?,?,?,?,?,?,?,?,?)',(case,target,1,r['valid'],r['exactTemplate'],1,r['tracker'],r['movesBefore']!=r['movesAfter'],status,canon(r)))
        before=r['ribbonsBefore']; after=r['ribbonsAfter']
        for key in sorted(set(before)|set(after)):
            if key not in before:
                change='TargetOnly'
            elif key not in after:
                change='SourceOnly'
            elif before[key]!=after[key]:
                change='Changed'
            else:
                continue
            db.execute('INSERT INTO gen3_modern_ribbon_delta VALUES(?,?,?,?,?,?)',(case,target,key,canon(before[key]) if key in before else None,canon(after[key]) if key in after else None,change))
    assert (converted,valid_exact,identity)==(doc['converted'],doc['validAndExact'],doc['identityPreserved'])
    assert (converted,identity)==(415,415)
    # Exact-template choice may vary across regenerated trainer contexts. Keep the
    # observed classification rather than forcing today's diagnostic counts.
    db.execute("CREATE VIEW gen3_modern_coverage AS SELECT destination,COUNT(*) AS attempted,SUM(converted) AS converted,SUM(status='ValidExact') AS valid_exact,SUM(status='ValidDifferentTemplate') AS valid_different,SUM(status='InvalidProjection') AS invalid_projection,SUM(status='NoNativeProjection') AS no_projection,SUM(move_changed) AS changed_moves FROM gen3_modern_projection GROUP BY destination")
    db.execute("CREATE VIEW gen3_modern_species_coverage AS SELECT g.species,p.destination,COUNT(*) AS attempted,SUM(p.converted) AS converted,SUM(p.status='ValidExact') AS valid_exact FROM gen3_modern_projection p JOIN gen3_transfer_case c USING(case_id) JOIN gen3_gift g ON g.id=c.template_id GROUP BY g.species,p.destination")
    db.execute('INSERT INTO metadata VALUES(?,?)',('gen3ModernProjectionCatalog',canon({k:v for k,v in doc.items() if k!='rows'})))


def import_gen3_transfer_diagnostics(db, ribbon, pcjp, gen3, summary, require_selection=False):
    for doc in (ribbon, pcjp):
        assert doc['schemaVersion']==1 and doc['sourceCommit']==summary['sourceCommit']
        assert doc['coreRevision']==gen3['coreRevision']
        assert doc['count']==len(doc['rows']) and doc['scope']
    # Earned ribbon controls are synthetic offline witnesses, never retail/HOME evidence.
    db.execute("""CREATE TABLE gen3_ribbon_control(case_id INTEGER NOT NULL REFERENCES gen3_transfer_case(case_id), destination TEXT NOT NULL, family TEXT NOT NULL, source_field TEXT, converted INTEGER NOT NULL CHECK(converted IN (0,1)), valid INTEGER, exact_template INTEGER, champion_state TEXT NOT NULL CHECK(champion_state IN ('Present','Absent','Unmapped','NoNativeProjection')), raw_json TEXT NOT NULL, PRIMARY KEY(case_id,destination))""")
    targets={'PK3','PK4','PK5','PK6','PK7','PB7','PK8','PB8','PA8','PK9','PA9'}
    families=set(ribbon['families'])
    assert families and families <= {'WISHMKR','MYSTRY','PCJP5HatchedProjection'}, 'No native legal nonzero ribbon controls'
    assert len(families)==len(ribbon['families'])
    assert len(ribbon['rows'])==11*len(families)
    grouped={}
    source_fields={}
    for r in ribbon['rows']:
        if r['destination']!='PK3':
            continue
        family=r['family']
        assert family not in source_fields and family in families
        assert r['converted'] and r['valid'] and r['exactTemplate']
        snap=r['ribbons']
        candidates=[k for k in ('RibbonChampionG3','RibbonChampion') if snap.get(k) is True]
        assert candidates, 'Missing native nonzero champion ribbon'
        declared=r.get('sourceField')
        assert declared is None or declared in candidates
        source_fields[family]=declared or candidates[0]
    assert set(source_fields)==families
    for r in ribbon['rows']:
        case=r['caseId']; family=r['family']; target=r['destination']
        base=db.execute('SELECT template_id,family FROM gen3_transfer_case WHERE case_id=?',(case,)).fetchone()
        assert base==(r['templateId'],family) and family in families and target in targets
        assert isinstance(r['converted'],bool)
        group=grouped.setdefault(family,{})
        assert target not in group
        group[target]=r
        state='NoNativeProjection'
        if r['converted']:
            assert isinstance(r['valid'],bool) and isinstance(r['exactTemplate'],bool) and r['report']
            assert r.get('sourceField',source_fields[family])==source_fields[family]
            snap=r['ribbons']
            # Prefer explicit generation-qualified field; the generic alias is
            # only accepted in the native PK3 format, never in modern formats.
            key='RibbonChampionG3' if 'RibbonChampionG3' in snap else ('RibbonChampion' if target=='PK3' and 'RibbonChampion' in snap else None)
            if key is None:
                state='Unmapped'
            else:
                assert isinstance(snap[key],bool)
                state='Present' if snap[key] else 'Absent'
            if target=='PK3':
                assert r['valid'] and r['exactTemplate'] and snap.get(source_fields[family]) is True and state=='Present'
        else:
            assert target not in {'PK3','PK4','PK5','PK6','PK7'}
        db.execute('INSERT INTO gen3_ribbon_control VALUES(?,?,?,?,?,?,?,?,?)',(case,target,family,source_fields[family],r['converted'],r.get('valid'),r.get('exactTemplate'),state,canon(r)))
    assert set(grouped)==families
    for family, group in grouped.items():
        assert set(group)==targets and len({r['caseId'] for r in group.values()})==1
        assert all(r.get('sourceField',source_fields[family])==source_fields[family] for r in group.values())
    db.execute("""CREATE VIEW gen3_ribbon_control_coverage AS SELECT destination, COUNT(*) AS attempted, SUM(converted) AS converted, SUM(champion_state='Present') AS present, SUM(champion_state='Absent') AS absent, SUM(champion_state='Unmapped') AS unmapped, SUM(champion_state='NoNativeProjection') AS no_projection FROM gen3_ribbon_control GROUP BY destination""")
    # Counterfactual probes retain both outcomes and are never joined as accepted
    # replacements for original projections.
    db.execute("""CREATE TABLE gen3_pcjp_move_probe(case_id INTEGER NOT NULL,destination TEXT NOT NULL,move_changed INTEGER NOT NULL,original_valid INTEGER NOT NULL,probe_valid INTEGER NOT NULL,probe_exact INTEGER NOT NULL,classification TEXT NOT NULL,raw_json TEXT NOT NULL,PRIMARY KEY(case_id,destination),FOREIGN KEY(case_id,destination) REFERENCES gen3_modern_projection(case_id,destination))""")
    expected={(c,t) for c,t in db.execute("SELECT p.case_id,p.destination FROM gen3_modern_projection p JOIN gen3_transfer_case c USING(case_id) WHERE c.family='PCJP5HatchedProjection' AND p.converted=1 AND p.exact_template=0")}
    assert len(pcjp['rows'])==len(expected)
    assert {(r['caseId'],r['destination']) for r in pcjp['rows']}==expected
    for r in pcjp['rows']:
        case=r['caseId']; target=r['destination']
        raw,=db.execute('SELECT raw_json FROM gen3_modern_projection WHERE case_id=? AND destination=?',(case,target)).fetchone()
        base=json.loads(raw)
        assert r['templateId']==base['templateId'] and r['seed']==base['seed']
        assert r['originalMoves']==base['movesBefore'] and r['projectedMoves']==base['movesAfter']
        assert r['originalValid']==base['valid'] and r['originalExact'] is False and base['exactTemplate'] is False
        assert all(isinstance(r[k],bool) for k in ('originalValid','probeValid','probeExact'))
        assert r['probeReport']
        changed=r['originalMoves']!=r['projectedMoves']
        classification=('UnchangedMoves' if not changed else 'ExactMatchRestored' if r['probeExact'] else 'StillAmbiguous')
        db.execute('INSERT INTO gen3_pcjp_move_probe VALUES(?,?,?,?,?,?,?,?)',(case,target,changed,r['originalValid'],r['probeValid'],r['probeExact'],classification,canon(r)))
    db.execute("""CREATE VIEW gen3_pcjp_move_probe_coverage AS SELECT destination,classification,COUNT(*) AS count,SUM(probe_valid) AS probe_valid FROM gen3_pcjp_move_probe GROUP BY destination,classification""")
    for key, doc in (('gen3RibbonControlCatalog',ribbon),('gen3PcjpMoveProbeCatalog',pcjp)):
        db.execute('INSERT INTO metadata VALUES(?,?)',(key,canon({k:v for k,v in doc.items() if k!='rows'})))
    print(f"CT-038N11E18 diagnostics: ribbon families={len(families)} observations={len(ribbon['rows'])}; PCJP probes={len(expected)}")
    print('Ribbon coverage:',db.execute('SELECT * FROM gen3_ribbon_control_coverage ORDER BY destination').fetchall())
    print('PCJP probe coverage:',db.execute('SELECT * FROM gen3_pcjp_move_probe_coverage ORDER BY destination,classification').fetchall())
    selection_keys={'sourceMetadata','targetMetadata','sourceSelection','targetSelection'}
    if require_selection or any(selection_keys & r.keys() for r in pcjp['rows']):
        import_pcjp_selection(db, pcjp, expected)


def import_pcjp_selection(db, doc, expected):
    db.execute("""CREATE TABLE gen3_pcjp_selection(case_id INTEGER NOT NULL,destination TEXT NOT NULL,stage TEXT NOT NULL CHECK(stage IN ('Source','Target')),valid INTEGER NOT NULL,selected_type TEXT NOT NULL,selected_gift_ordinal INTEGER,selected_exact INTEGER NOT NULL,pid_type TEXT NOT NULL,derived_pid_type TEXT NOT NULL,manual_flag TEXT NOT NULL,candidate_count INTEGER NOT NULL,expected_candidate_present INTEGER NOT NULL,raw_json TEXT NOT NULL,PRIMARY KEY(case_id,destination,stage),FOREIGN KEY(case_id,destination) REFERENCES gen3_pcjp_move_probe(case_id,destination))""")
    db.execute("""CREATE TABLE gen3_pcjp_candidate(case_id INTEGER NOT NULL,destination TEXT NOT NULL,stage TEXT NOT NULL,ordinal INTEGER NOT NULL,encounter_type TEXT NOT NULL,gift_ordinal INTEGER,exact_template INTEGER NOT NULL,method TEXT,description TEXT NOT NULL,raw_json TEXT NOT NULL,PRIMARY KEY(case_id,destination,stage,ordinal),FOREIGN KEY(case_id,destination,stage) REFERENCES gen3_pcjp_selection(case_id,destination,stage))""")
    db.execute("""CREATE TABLE gen3_pcjp_metadata_delta(case_id INTEGER NOT NULL,destination TEXT NOT NULL,field TEXT NOT NULL,before_json TEXT,after_json TEXT,classification TEXT NOT NULL CHECK(classification IN ('Changed','Unchanged','SourceOnly','TargetOnly')),PRIMARY KEY(case_id,destination,field),FOREIGN KEY(case_id,destination) REFERENCES gen3_pcjp_move_probe(case_id,destination))""")
    for r in doc['rows']:
        case,target=r['caseId'],r['destination']
        assert (case,target) in expected
        source,target_meta=r['sourceMetadata'],r['targetMetadata']
        assert isinstance(source,dict) and isinstance(target_meta,dict) and source and target_meta
        # Preserve unsupported fields separately from changed values.
        for k in sorted(source.keys()|target_meta.keys()):
            before=canon(source[k]) if k in source else None
            after=canon(target_meta[k]) if k in target_meta else None
            classification=('TargetOnly' if k not in source else 'SourceOnly' if k not in target_meta else 'Unchanged' if before==after else 'Changed')
            db.execute('INSERT INTO gen3_pcjp_metadata_delta VALUES(?,?,?,?,?,?)',(case,target,k,before,after,classification))
        for stage,key in (('Source','sourceSelection'),('Target','targetSelection')):
            sel=r[key]; match=sel['selected']; candidates=sel['candidates']
            assert type(sel['valid']) is bool and type(match['exact']) is bool
            assert type(sel['expectedCandidatePresent']) is bool
            assert sel['candidateCount']==len(candidates)
            assert sel['expectedCandidatePresent']==any(c['exact'] for c in candidates)
            assert all(type(c['exact']) is bool for c in candidates)
            assert all(isinstance(sel[k],str) and sel[k] for k in ('pidType','derivedPidType','manualFlag'))
            if stage=='Target':
                # Independent diagnostic clone must agree with the baseline selection.
                assert sel['valid']==r['originalValid'] and match['exact']==r['originalExact']
            db.execute('INSERT INTO gen3_pcjp_selection VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?)',(case,target,stage,sel['valid'],match['type'],match.get('giftOrdinal'),match['exact'],sel['pidType'],sel['derivedPidType'],sel['manualFlag'],len(candidates),sel['expectedCandidatePresent'],canon(sel)))
            for i,c in enumerate(candidates):
                db.execute('INSERT INTO gen3_pcjp_candidate VALUES(?,?,?,?,?,?,?,?,?,?)',(case,target,stage,i,c['type'],c.get('giftOrdinal'),c['exact'],c.get('method'),c['description'],canon(c)))
    assert db.execute('SELECT COUNT(*) FROM gen3_pcjp_selection').fetchone()[0]==2*len(expected)
    db.execute("""CREATE VIEW gen3_pcjp_selection_comparison AS SELECT s.case_id,s.destination,s.pid_type AS source_pid_type,t.pid_type AS target_pid_type,s.derived_pid_type AS source_derived_pid_type,t.derived_pid_type AS target_derived_pid_type,s.selected_exact AS source_exact,t.selected_exact AS target_exact,s.candidate_count AS source_candidates,t.candidate_count AS target_candidates,CASE WHEN t.selected_exact=1 THEN 'ExactSelected' WHEN t.expected_candidate_present=1 THEN 'ExpectedCandidateNotSelected' ELSE 'ExpectedCandidateNotYielded' END AS classification FROM gen3_pcjp_selection s JOIN gen3_pcjp_selection t ON s.case_id=t.case_id AND s.destination=t.destination WHERE s.stage='Source' AND t.stage='Target'""")
    db.execute("""CREATE VIEW gen3_pcjp_metadata_coverage AS SELECT field,classification,COUNT(*) AS count FROM gen3_pcjp_metadata_delta GROUP BY field,classification""")
    print('CT-038N11E14F selection observations:',db.execute('SELECT COUNT(*) FROM gen3_pcjp_selection').fetchone()[0])
    print('PCJP selection coverage:',db.execute('SELECT classification,COUNT(*) FROM gen3_pcjp_selection_comparison GROUP BY classification').fetchall())
    print('PCJP PID correlation coverage:',db.execute('SELECT source_pid_type,target_pid_type,source_derived_pid_type,target_derived_pid_type,COUNT(*) FROM gen3_pcjp_selection_comparison GROUP BY 1,2,3,4').fetchall())
    print('PCJP changed metadata:',db.execute("SELECT field,classification,count FROM gen3_pcjp_metadata_coverage WHERE classification!='Unchanged' ORDER BY field,classification").fetchall())
    selections=[(r['caseId'],r['destination'],stage,r[key]) for r in doc['rows'] for stage,key in (('Source','sourceSelection'),('Target','targetSelection'))]
    if any('expectedCorrelation' in sel for _,_,_,sel in selections):
        db.execute("""CREATE TABLE gen3_pcjp_correlation_trace(case_id INTEGER NOT NULL,destination TEXT NOT NULL,stage TEXT NOT NULL,raw_type TEXT NOT NULL,raw_origin_seed INTEGER NOT NULL,independent_rating TEXT NOT NULL,independent_derived_type TEXT NOT NULL,expected_ordinal INTEGER NOT NULL,raw_json TEXT NOT NULL,PRIMARY KEY(case_id,destination,stage),FOREIGN KEY(case_id,destination,stage) REFERENCES gen3_pcjp_selection(case_id,destination,stage))""")
        db.execute("""CREATE TABLE gen3_pcjp_candidate_trace(case_id INTEGER NOT NULL,destination TEXT NOT NULL,stage TEXT NOT NULL,ordinal INTEGER NOT NULL,yield_pid_type TEXT NOT NULL,yield_derived_type TEXT NOT NULL,yield_flag TEXT NOT NULL,independent_rating TEXT NOT NULL,independent_derived_type TEXT NOT NULL,PRIMARY KEY(case_id,destination,stage,ordinal),FOREIGN KEY(case_id,destination,stage,ordinal) REFERENCES gen3_pcjp_candidate(case_id,destination,stage,ordinal))""")
        for case,dest,stage,sel in selections:
            trace=sel['expectedCorrelation']
            for k in ('rawOriginSeed','revisedOriginSeed','revisedEncounterSeed'):
                assert type(trace[k]) is int and 0<=trace[k]<=0xffffffff
            for k in ('rawType','rating','derivedType'):
                assert isinstance(trace[k],str) and trace[k]
            ordinal=next((i for i,c in enumerate(sel['candidates']) if c['exact']),-1)
            assert sel['expectedOrdinal']==ordinal
            db.execute('INSERT INTO gen3_pcjp_correlation_trace VALUES(?,?,?,?,?,?,?,?,?)',(case,dest,stage,trace['rawType'],trace['rawOriginSeed'],trace['rating'],trace['derivedType'],ordinal,canon(trace)))
            for i,c in enumerate(sel['candidates']):
                keys=('yieldPidType','yieldDerivedType','yieldFlag','independentRating','independentDerivedType')
                assert all(isinstance(c[k],str) and c[k] for k in keys)
                db.execute('INSERT INTO gen3_pcjp_candidate_trace VALUES(?,?,?,?,?,?,?,?,?)',(case,dest,stage,i,*(c[k] for k in keys)))
        assert db.execute('SELECT COUNT(*) FROM gen3_pcjp_correlation_trace').fetchone()[0]==2*len(expected)
        assert db.execute('SELECT COUNT(*) FROM gen3_pcjp_candidate_trace').fetchone()[0]==db.execute('SELECT COUNT(*) FROM gen3_pcjp_candidate').fetchone()[0]
        print('CT-038N11E14G independent correlation:',db.execute('SELECT stage,raw_type,independent_rating,independent_derived_type,COUNT(*) FROM gen3_pcjp_correlation_trace GROUP BY 1,2,3,4').fetchall())
        print('PCJP expected candidate yield:',db.execute("""SELECT t.stage,t.independent_rating,c.yield_derived_type,c.yield_flag,COUNT(*) FROM gen3_pcjp_correlation_trace t JOIN gen3_pcjp_candidate_trace c ON t.case_id=c.case_id AND t.destination=c.destination AND t.stage=c.stage AND t.expected_ordinal=c.ordinal GROUP BY 1,2,3,4""").fetchall())

    if any('secondary' in sel for _,_,_,sel in selections):
        db.execute("""CREATE TABLE gen3_pcjp_secondary_check(case_id INTEGER NOT NULL,destination TEXT NOT NULL,stage TEXT NOT NULL,ordinal INTEGER NOT NULL,encounter_type TEXT NOT NULL,gift_ordinal INTEGER,exact_template INTEGER NOT NULL,selected INTEGER NOT NULL,basic_valid INTEGER NOT NULL,basic_code TEXT NOT NULL,relearn_valid INTEGER NOT NULL,moves_valid INTEGER NOT NULL,evolution_valid INTEGER NOT NULL,evolution_code TEXT NOT NULL,ot_memory_valid INTEGER,ht_memory_valid INTEGER,match_rating TEXT NOT NULL,raw_json TEXT NOT NULL,PRIMARY KEY(case_id,destination,stage,ordinal),FOREIGN KEY(case_id,destination,stage) REFERENCES gen3_pcjp_selection(case_id,destination,stage))""")
        for case,dest,stage,sel in selections:
            checks=sel['secondary']
            assert isinstance(checks,list)
            for i,c in enumerate(checks):
                assert c['ordinal']==i
                flags=('exact','selected','basicValid','relearnValid','movesValid','evolutionValid')
                assert all(type(c[k]) is bool for k in flags)
                for k in ('otMemoryValid','htMemoryValid'):
                    assert c.get(k) is None or type(c[k]) is bool
                for slots,valid in (('relearnSlots','relearnValid'),('moveSlots','movesValid')):
                    assert len(c[slots])==4 and all(type(v) is bool for v in c[slots])
                    assert all(c[slots])==c[valid]
                assert all(isinstance(c[k],str) and c[k] for k in ('type','basicCode','evolutionCode','matchRating'))
                db.execute('INSERT INTO gen3_pcjp_secondary_check VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)',(case,dest,stage,i,c['type'],c.get('giftOrdinal'),c['exact'],c['selected'],c['basicValid'],c['basicCode'],c['relearnValid'],c['movesValid'],c['evolutionValid'],c['evolutionCode'],c.get('otMemoryValid'),c.get('htMemoryValid'),c['matchRating'],canon(c)))
        db.execute("""CREATE VIEW gen3_pcjp_secondary_coverage AS SELECT stage,exact_template,selected,COUNT(*) AS candidates,SUM(basic_valid=0) AS basic_failed,SUM(relearn_valid=0) AS relearn_failed,SUM(moves_valid=0) AS moves_failed,SUM(evolution_valid=0) AS evolution_failed,SUM(ot_memory_valid=0) AS ot_memory_failed,SUM(ht_memory_valid=0) AS ht_memory_failed FROM gen3_pcjp_secondary_check GROUP BY stage,exact_template,selected""")
        print('CT-038N11E14I secondary observations:',db.execute('SELECT COUNT(*) FROM gen3_pcjp_secondary_check').fetchone()[0])
        print('PCJP independent secondary coverage:',db.execute('SELECT * FROM gen3_pcjp_secondary_coverage ORDER BY stage,exact_template,selected').fetchall())
        # Independent checks are not an exact replay of EncounterFinder's
        # short-circuit / peek behavior. Preserve that distinction in the view.
        db.execute("""CREATE VIEW gen3_pcjp_candidate_priority AS
            SELECT case_id,destination,stage,
              MIN(CASE WHEN exact_template=1 THEN ordinal END) AS expected_ordinal,
              MIN(CASE WHEN selected=1 THEN ordinal END) AS selected_ordinal,
              SUM(exact_template=1) AS expected_count,
              SUM(selected=1) AS selected_count,
              SUM(CASE WHEN exact_template=0 AND moves_valid=0 THEN 1 ELSE 0 END) AS competing_moves_failed,
              SUM(CASE WHEN exact_template=0 AND basic_valid=1 AND relearn_valid=1 AND moves_valid=1
                 AND evolution_valid=1 AND COALESCE(ot_memory_valid,1)=1 AND COALESCE(ht_memory_valid,1)=1
                 AND match_rating IN ('Match','NotApplicable') THEN 1 ELSE 0 END) AS competing_independent_pass
            FROM gen3_pcjp_secondary_check GROUP BY case_id,destination,stage""")
        db.execute("""CREATE VIEW gen3_pcjp_priority_comparison AS
            SELECT s.case_id,s.destination,s.expected_ordinal AS source_expected_ordinal,
              s.selected_ordinal AS source_selected_ordinal,t.expected_ordinal AS target_expected_ordinal,
              t.selected_ordinal AS target_selected_ordinal,s.competing_moves_failed AS source_competing_moves_failed,
              t.competing_moves_failed AS target_competing_moves_failed,
              s.competing_independent_pass AS source_competing_independent_pass,
              t.competing_independent_pass AS target_competing_independent_pass,
              CASE WHEN t.expected_count!=1 OR t.selected_count!=1 THEN 'NonUniqueOrMissing'
                   WHEN t.selected_ordinal<t.expected_ordinal THEN 'EarlierAlternativeSelected'
                   WHEN t.selected_ordinal>t.expected_ordinal THEN 'LaterAlternativeSelected'
                   ELSE 'ExpectedOrdinalSelected' END AS target_priority_class
            FROM gen3_pcjp_candidate_priority s JOIN gen3_pcjp_candidate_priority t
            ON s.case_id=t.case_id AND s.destination=t.destination WHERE s.stage='Source' AND t.stage='Target'""")
        assert db.execute('SELECT COUNT(*) FROM gen3_pcjp_priority_comparison').fetchone()[0]==len(expected)
        print('CT-038N11E14J priority coverage:',db.execute('SELECT target_priority_class,COUNT(*) FROM gen3_pcjp_priority_comparison GROUP BY 1').fetchall())
        print('PCJP candidate priority detail:',db.execute('SELECT * FROM gen3_pcjp_priority_comparison ORDER BY destination,case_id').fetchall())

        print('PCJP original candidate checks:',db.execute('SELECT destination,stage,basic_code,relearn_valid,moves_valid,evolution_code,ot_memory_valid,ht_memory_valid,match_rating,COUNT(*) FROM gen3_pcjp_secondary_check WHERE exact_template=1 GROUP BY 1,2,3,4,5,6,7,8,9 ORDER BY 1,2').fetchall())


def import_memory_ribbon_structure(db, doc, gen3, summary):
    assert doc['schemaVersion']==1 and doc['sourceCommit']==summary['sourceCommit']
    assert doc['coreRevision']==gen3['coreRevision'] and doc['scope']
    assert doc['count']==len(doc['rows'])==76
    categories=('Cool','Beauty','Cute','Smart','Tough')
    g3=['RibbonG3'+c+r for c in categories for r in ('','Super','Hyper','Master')]
    g4=['RibbonG4'+c+r for c in categories for r in ('','Great','Ultra','Master')]
    battle=['RibbonWinning','RibbonVictory','RibbonAbility','RibbonAbilityGreat','RibbonAbilityDouble','RibbonAbilityMulti','RibbonAbilityPair','RibbonAbilityWorld']
    contest=g3+g4
    cases={}
    for c in categories:
        for n in range(5):
            cases['Gen3CountExpansion',f'{c}:{n}']=(set(('RibbonG3'+c+r) for r in ('','Super','Hyper','Master')[:n]),set())
    for k in contest+battle:
        cases['SingleBit',k]=({k},set()) if k in contest else (set(),{k})
    cases['Boundary','Empty']=(set(),set())
    cases['Boundary','All']=(set(contest),set(battle))
    cases['Mixed','Gen3+Gen4']=(set(g3+g4[:7]),set(battle[:3]))
    assert len(cases)==76
    targets={'PB7','PK8','PB8','PA8','PK9','PA9'}
    db.execute("CREATE TABLE gen3_memory_ribbon_field(name TEXT PRIMARY KEY,category TEXT NOT NULL,source_generation INTEGER NOT NULL,target_field TEXT NOT NULL)")
    db.executemany('INSERT INTO gen3_memory_ribbon_field VALUES(?,?,?,?)',[(k,'Contest',3 if k in g3 else 4,'RibbonCountMemoryContest') for k in contest]+[(k,'Battle',3 if k in battle[:2] else 4,'RibbonCountMemoryBattle') for k in battle])
    db.execute("CREATE TABLE gen3_memory_ribbon_case(scenario TEXT NOT NULL,field TEXT NOT NULL,expected_contest INTEGER NOT NULL CHECK(expected_contest BETWEEN 0 AND 40),expected_battle INTEGER NOT NULL CHECK(expected_battle BETWEEN 0 AND 8),pk6_contest INTEGER NOT NULL,pk6_battle INTEGER NOT NULL,pk7_contest INTEGER NOT NULL,pk7_battle INTEGER NOT NULL,raw_json TEXT NOT NULL,PRIMARY KEY(scenario,field))")
    db.execute("CREATE TABLE gen3_memory_ribbon_case_field(scenario TEXT NOT NULL,field TEXT NOT NULL,ribbon TEXT NOT NULL REFERENCES gen3_memory_ribbon_field(name),PRIMARY KEY(scenario,field,ribbon),FOREIGN KEY(scenario,field) REFERENCES gen3_memory_ribbon_case(scenario,field))")
    db.execute("CREATE TABLE gen3_memory_ribbon_projection(scenario TEXT NOT NULL,field TEXT NOT NULL,destination TEXT NOT NULL,converted INTEGER NOT NULL CHECK(converted IN (0,1)),status TEXT NOT NULL,contest INTEGER,battle INTEGER,contest_flag INTEGER,battle_flag INTEGER,counts_preserved INTEGER,flags_consistent INTEGER,raw_json TEXT NOT NULL,PRIMARY KEY(scenario,field,destination),FOREIGN KEY(scenario,field) REFERENCES gen3_memory_ribbon_case(scenario,field))")
    seen=set()
    for r in doc['rows']:
        key=(r['scenario'],r['field'])
        assert key in cases and key not in seen
        seen.add(key)
        c,b=cases[key]; nc,nb=len(c),len(b)
        assert len(r['pk5ContestFields'])==nc and set(r['pk5ContestFields'])==c
        assert len(r['pk5BattleFields'])==nb and set(r['pk5BattleFields'])==b
        assert (r['expectedContest'],r['expectedBattle'])==(nc,nb)
        assert (r['pk6Contest'],r['pk6Battle'])==(nc,nb)==(r['pk7Contest'],r['pk7Battle'])
        db.execute('INSERT INTO gen3_memory_ribbon_case VALUES(?,?,?,?,?,?,?,?,?)',(*key,nc,nb,r['pk6Contest'],r['pk6Battle'],r['pk7Contest'],r['pk7Battle'],canon(r)))
        db.executemany('INSERT INTO gen3_memory_ribbon_case_field VALUES(?,?,?)',[(*key,k) for k in sorted(c|b)])
        ps=r['projections']
        assert len(ps)==6 and {p['destination'] for p in ps}==targets
        for p in ps:
            converted=p['converted']; status=p['status']
            assert isinstance(converted,bool)
            if not converted:
                assert status=='NoNativeProjection'
            elif status=='Unmapped':
                assert 'contest' not in p and 'battle' not in p
            else:
                assert status in ('CountsPreserved','CountsChanged')
                assert all(type(p[k]) is bool for k in ('contestFlag','battleFlag','flagsConsistent','countsPreserved'))
                assert type(p['contest']) is int and 0<=p['contest']<=255
                assert type(p['battle']) is int and 0<=p['battle']<=255
                preserved=(p['contest'],p['battle'])==(nc,nb)
                flags=(p['contestFlag'],p['battleFlag'])==(nc!=0,nb!=0)
                assert p['countsPreserved']==preserved and p['flagsConsistent']==flags
                assert status==('CountsPreserved' if preserved else 'CountsChanged')
            db.execute('INSERT INTO gen3_memory_ribbon_projection VALUES(?,?,?,?,?,?,?,?,?,?,?,?)',(*key,p['destination'],converted,status,p.get('contest'),p.get('battle'),p.get('contestFlag'),p.get('battleFlag'),p.get('countsPreserved'),p.get('flagsConsistent'),canon(p)))
    assert seen==set(cases)
    assert db.execute('SELECT COUNT(*) FROM gen3_memory_ribbon_projection').fetchone()[0]==456
    db.execute("CREATE VIEW gen3_memory_ribbon_coverage AS SELECT destination, COUNT(*) AS attempted,SUM(converted) AS converted,SUM(status='CountsPreserved') AS preserved,SUM(status='CountsChanged') AS changed,SUM(status='Unmapped') AS unmapped,SUM(status='NoNativeProjection') AS no_projection,SUM(flags_consistent=1) AS flags_consistent,SUM(flags_consistent=0) AS flags_inconsistent FROM gen3_memory_ribbon_projection GROUP BY destination")
    db.execute('INSERT INTO metadata VALUES(?,?)',('gen3MemoryRibbonStructuralCatalog',canon({k:v for k,v in doc.items() if k not in ('rows','supplementalRows')})))
    print('CT-038N11E19 structural cases=76 modern attempts=456 fields=48')
    print('Memory ribbon coverage:',db.execute('SELECT * FROM gen3_memory_ribbon_coverage ORDER BY destination').fetchall())
    if 'supplementalRows' in doc:
        supplemental=doc['supplementalRows']
        assert doc['supplementalCount']==len(supplemental)==228
        db.execute("""CREATE TABLE gen3_memory_ribbon_supplemental(scenario TEXT NOT NULL,field TEXT NOT NULL,destination TEXT NOT NULL,source_case_id INTEGER NOT NULL,source_species INTEGER NOT NULL,converted INTEGER NOT NULL,status TEXT NOT NULL,counts_preserved INTEGER,flags_consistent INTEGER,raw_json TEXT NOT NULL,PRIMARY KEY(scenario,field,destination),FOREIGN KEY(scenario,field) REFERENCES gen3_memory_ribbon_case(scenario,field),FOREIGN KEY(source_case_id,destination) REFERENCES gen3_modern_projection(case_id,destination))""")
        seen=set()
        sources={}
        for r in supplemental:
            key=(r['scenario'],r['field'])
            assert key in cases
            c,b=cases[key]; nc,nb=len(c),len(b)
            assert len(r['pk5ContestFields'])==nc and set(r['pk5ContestFields'])==c
            assert len(r['pk5BattleFields'])==nb and set(r['pk5BattleFields'])==b
            assert (r['expectedContest'],r['expectedBattle'])==(nc,nb)==(r['pk6Contest'],r['pk6Battle'])==(r['pk7Contest'],r['pk7Battle'])
            assert len(r['projections'])==1
            p=r['projections'][0]; dest=p['destination']; source=r['sourceCaseId']; species=r['sourceSpecies']
            assert dest in {'PB7','PA8','PA9'} and (*key,dest) not in seen
            seen.add((*key,dest))
            assert sources.setdefault(dest,(source,species))==(source,species)
            raw,=db.execute('SELECT raw_json FROM gen3_modern_projection WHERE case_id=? AND destination=?',(source,dest)).fetchone()
            original=json.loads(raw)
            assert original['converted'] and original['species']==species
            converted=p['converted']; status=p['status']
            assert type(converted) is bool
            if not converted:
                assert status=='NoNativeProjection'
            elif status=='Unmapped':
                assert 'contest' not in p and 'battle' not in p
            else:
                assert status in ('CountsPreserved','CountsChanged')
                assert all(type(p[k]) is bool for k in ('contestFlag','battleFlag','flagsConsistent','countsPreserved'))
                assert type(p['contest']) is int and 0<=p['contest']<=255
                assert type(p['battle']) is int and 0<=p['battle']<=255
                preserved=(p['contest'],p['battle'])==(nc,nb)
                flags=(p['contestFlag'],p['battleFlag'])==(nc!=0,nb!=0)
                assert p['countsPreserved']==preserved and p['flagsConsistent']==flags
                assert status==('CountsPreserved' if preserved else 'CountsChanged')
            db.execute('INSERT INTO gen3_memory_ribbon_supplemental VALUES(?,?,?,?,?,?,?,?,?,?)',(*key,dest,source,species,converted,status,p.get('countsPreserved'),p.get('flagsConsistent'),canon(r)))
        assert seen=={(*key,dest) for key in cases for dest in ('PB7','PA8','PA9')}
        db.execute("""CREATE VIEW gen3_memory_ribbon_supplemental_coverage AS SELECT destination,source_case_id,source_species,COUNT(*) AS attempted,SUM(converted) AS converted,SUM(counts_preserved=1) AS preserved,SUM(flags_consistent=1) AS flags_consistent FROM gen3_memory_ribbon_supplemental GROUP BY 1,2,3""")
        print('CT-038N11E12J supplemental coverage:',db.execute('SELECT * FROM gen3_memory_ribbon_supplemental_coverage ORDER BY destination').fetchall())



def import_gen3_gifts(db, doc, summary, ngc=None):
    assert doc['schemaVersion']==1
    assert doc['sourceCommit']==summary['sourceCommit'] and doc['coreAssembly']==summary['coreAssembly'], 'Gen3 gift provenance mismatch'
    revision=doc['coreRevision']
    assert len(revision)==40 and all(c in '0123456789abcdef' for c in revision)
    if ngc is not None:
        assert revision==ngc['coreRevision'], 'Mixed pinned Core revisions'
    expected={
        'Encounters3RSE.ColoGiftsR':('EncounterGift3Colo','ColosseumGift'),
        'Encounters3RSE.ColoGiftsS':('EncounterGift3Colo','ColosseumGift'),
        'EncountersWC3.Encounter_WC3':('EncounterGift3','ExplicitGift'),
        'EncountersWC3.PCNY':('EncounterGift3NY','PCNYDistribution'),
        'EncountersWC3.PCJP':('EncounterGift3JPN','PCJPDistribution'),
    }
    groups={g['source']:g for g in doc['groups']}
    assert len(groups)==len(doc['groups'])==5 and set(groups)==set(expected)
    assert len(doc['rows'])==doc['count']==sum(g['count'] for g in groups.values())
    assert len({r['id'] for r in doc['rows']})==doc['count']
    db.execute('CREATE TABLE gen3_gift_source(source TEXT PRIMARY KEY, count INTEGER NOT NULL, raw_json TEXT NOT NULL)')
    db.execute('CREATE TABLE gen3_gift(id TEXT PRIMARY KEY, source TEXT NOT NULL REFERENCES gen3_gift_source(source), ordinal INTEGER NOT NULL, species INTEGER NOT NULL, form INTEGER NOT NULL, version TEXT NOT NULL, encounter_type TEXT NOT NULL, method TEXT NOT NULL, shiny_policy TEXT NOT NULL, is_egg INTEGER NOT NULL, identity_kind TEXT NOT NULL, ot TEXT, tid16 INTEGER, sid16 INTEGER, distribution_code INTEGER, identity_json TEXT NOT NULL, raw_json TEXT NOT NULL, UNIQUE(source,ordinal))')
    db.execute('CREATE INDEX gen3_gift_species ON gen3_gift(species,form)')
    db.execute('CREATE INDEX gen3_gift_method ON gen3_gift(method,shiny_policy)')
    db.execute('CREATE INDEX gen3_gift_identity ON gen3_gift(identity_kind,distribution_code,tid16)')
    for name,g in groups.items():
        rs=[r for r in doc['rows'] if r['source']==name]
        assert len(rs)==g['count']>0 and {r['ordinal'] for r in rs}==set(range(g['count']))
        db.execute('INSERT INTO gen3_gift_source VALUES(?,?,?)',(name,g['count'],canon(g)))
        for r in rs:
            identity=r['identity']; kind=identity['kind']
            assert (r['encounterType'],kind)==expected[name]
            assert r['id']==f"{revision}:{name}:{r['ordinal']}"
            assert 1<=r['species']<=386 and r['form']==0 and r['method']
            if kind=='ExplicitGift':
                for key,raw in [('tid16','rawTid16'),('sid16','rawSid16')]:
                    assert identity[key]==(None if identity[raw]==65535 else identity[raw])
                assert identity['hatchedIdentityMayDiffer']==r['isEgg']
            elif kind in ('PCNYDistribution','PCJPDistribution'):
                assert identity['sid16']==0 and r['shinyPolicy']=='Never' and not r['isEgg']
            db.execute('INSERT INTO gen3_gift VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)',
                (r['id'],name,r['ordinal'],r['species'],r['form'],r['version'],r['encounterType'],r['method'],
                r['shinyPolicy'],r['isEgg'],kind,identity.get('ot'),identity.get('tid16'),identity.get('sid16'),
                identity.get('distributionCode'),canon(identity),canon(r)))
    assert db.execute('SELECT COUNT(*) FROM gen3_gift').fetchone()[0]==doc['count']
    db.execute('CREATE VIEW all_gift_templates AS SELECT template_id AS id, generation, species, form, version, shiny_policy, fixed_trainer, NULL AS method, raw_json FROM event_gift UNION ALL SELECT id, 3, species, form, version, shiny_policy, NULL, method, raw_json FROM gen3_gift')
    assert db.execute('SELECT COUNT(*) FROM all_gift_templates').fetchone()[0]==summary['eventGifts']+doc['count']
    if 'distributionRules' in doc:
        import_gen3_distributions(db, doc)
    if 'specialRng' in doc:
        import_gen3_rng(db, doc)
    db.execute('INSERT INTO metadata VALUES(?,?)',('gen3GiftCatalog',canon({k:v for k,v in doc.items() if k!='rows'})))


def build(source, output, require_complete=False, require_ngc=False, require_ngc_locks=False, require_gen3=False, require_gen3_distributions=False, require_gen3_rng=False, require_wishmkr_witnesses=False, require_mystry_witnesses=False, require_channel_witnesses=False, require_pcjp5_witnesses=False, require_gen3_transfer=False, require_gen3_modern=False, require_gen3_diagnostics=False, require_gen3_memory_ribbons=False, require_pcjp_selection=False, require_channel_transfer=False):
    source, output = Path(source), Path(output)
    if output.exists():
        raise FileExistsError(output)
    tmp = output.with_suffix(output.suffix + '.tmp')
    if tmp.exists():
        raise FileExistsError(tmp)
    try:
        # Commit/rollback before closing the handle; Windows requires closure before rename.
        with zipfile.ZipFile(source) as z, closing(sqlite3.connect(tmp)) as db, db:
            db.execute('PRAGMA foreign_keys=ON')
            db.executescript('''
            CREATE TABLE metadata(key TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE resource_manifest(name TEXT PRIMARY KEY, bytes INTEGER NOT NULL, sha256 TEXT NOT NULL);
            CREATE TABLE event_gift(template_id TEXT PRIMARY KEY, payload_sha256 TEXT NOT NULL, generation INTEGER NOT NULL, species INTEGER NOT NULL, form INTEGER NOT NULL, version TEXT, shiny_policy TEXT, fixed_trainer INTEGER, fixed_trainer_name INTEGER, fixed_trainer_id INTEGER, template_ot TEXT, tid16 INTEGER, sid16 INTEGER, raw_json TEXT NOT NULL);
            CREATE TABLE encounter_coverage(game TEXT PRIMARY KEY, requested INTEGER NOT NULL, unsupported INTEGER NOT NULL, unprocessed INTEGER NOT NULL, truncated INTEGER NOT NULL, candidates INTEGER NOT NULL, complete INTEGER NOT NULL, raw_json TEXT NOT NULL);
            CREATE TABLE encounter_query(game TEXT NOT NULL REFERENCES encounter_coverage(game), ordinal INTEGER NOT NULL, species INTEGER NOT NULL, form INTEGER NOT NULL, truncated INTEGER NOT NULL, candidate_count INTEGER NOT NULL, target_json TEXT NOT NULL, PRIMARY KEY(game,ordinal));
            CREATE TABLE encounter_projection(id TEXT PRIMARY KEY, game TEXT NOT NULL REFERENCES encounter_coverage(game), species INTEGER NOT NULL, form INTEGER NOT NULL, encounter_type TEXT, shiny_policy TEXT, raw_json TEXT NOT NULL);
            CREATE TABLE encounter_candidate(game TEXT NOT NULL, query_ordinal INTEGER NOT NULL, ordinal INTEGER NOT NULL, projection_id TEXT NOT NULL REFERENCES encounter_projection(id), PRIMARY KEY(game,query_ordinal,ordinal), FOREIGN KEY(game,query_ordinal) REFERENCES encounter_query(game,ordinal));
            CREATE INDEX gift_species ON event_gift(species,form,generation);
            CREATE INDEX gift_shiny ON event_gift(shiny_policy);
            CREATE INDEX query_species ON encounter_query(species,form,game);
            CREATE INDEX projection_species ON encounter_projection(species,form,game);
            CREATE INDEX candidate_projection ON encounter_candidate(projection_id);
            ''')
            names=z.namelist()
            assert len(names)==len(set(names))
            docs={}
            for name in names:
                data=z.read(name)
                docs[name]=json.loads(data)
                db.execute('INSERT INTO resource_manifest VALUES(?,?,?)',(name,len(data),sha(data)))
            summary=docs['summary.json']; gifts=docs['event-gifts.json']
            games = [g['game'] for g in summary['games']]
            assert games and len(games)==len(set(games)), 'Duplicate or missing game contexts'
            expected={'summary.json','event-gifts.json'} | {'encounters-'+g+'.json' for g in games}
            if require_ngc or require_ngc_locks or 'gamecube-native.json' in docs:
                expected.add('gamecube-native.json')
            if require_gen3 or require_gen3_distributions or require_gen3_rng or 'gen3-historical-gifts.json' in docs:
                expected.add('gen3-historical-gifts.json')
            if require_wishmkr_witnesses or 'gen3-wishmkr-witnesses.json' in docs:
                expected.update({'gen3-historical-gifts.json','gen3-wishmkr-witnesses.json'})
            if require_mystry_witnesses or 'gen3-mystry-witnesses.json' in docs:
                expected.update({'gen3-historical-gifts.json','gen3-mystry-witnesses.json'})
            if require_channel_transfer or 'gen3-channel-transfer-audit.json' in docs:
                expected.update({'gen3-historical-gifts.json','gen3-channel-witnesses.json','gen3-channel-transfer-audit.json'})
            if require_channel_witnesses or 'gen3-channel-witnesses.json' in docs:
                expected.update({'gen3-historical-gifts.json','gen3-channel-witnesses.json'})
            if require_pcjp5_witnesses or 'gen3-pcjp5-egg-witnesses.json' in docs:
                expected.update({'gen3-historical-gifts.json','gen3-pcjp5-egg-witnesses.json'})
            if require_gen3_transfer or 'gen3-transfer-witnesses.json' in docs:
                expected.update({'gen3-historical-gifts.json','gen3-wishmkr-witnesses.json','gen3-mystry-witnesses.json','gen3-pcjp5-egg-witnesses.json','gen3-transfer-witnesses.json'})
            if require_gen3_memory_ribbons or 'gen3-memory-ribbon-structural-audit.json' in docs:
                expected.update({'gen3-historical-gifts.json','gen3-memory-ribbon-structural-audit.json'})
            if require_gen3_diagnostics or require_pcjp_selection or {'gen3-ribbon-projection-audit.json','gen3-pcjp-modern-move-diagnostic.json'} & docs.keys():
                expected.update({'gen3-historical-gifts.json','gen3-wishmkr-witnesses.json','gen3-mystry-witnesses.json','gen3-pcjp5-egg-witnesses.json','gen3-transfer-witnesses.json','gen3-modern-projection-audit.json','gen3-ribbon-projection-audit.json','gen3-pcjp-modern-move-diagnostic.json'})
            if require_gen3_modern or 'gen3-modern-projection-audit.json' in docs:
                expected.update({'gen3-historical-gifts.json','gen3-wishmkr-witnesses.json','gen3-mystry-witnesses.json','gen3-pcjp5-egg-witnesses.json','gen3-transfer-witnesses.json','gen3-modern-projection-audit.json'})
            assert set(names)==expected, 'Missing or unexpected resource files'
            if require_complete:
                assert all(g['complete'] and g['truncatedQueries']==0 and g['unprocessedQueries']==0 for g in summary['games']), 'Incomplete encounter export'
            assert gifts['schemaVersion']==summary['schemaVersion']==1
            db.executemany('INSERT INTO metadata VALUES(?,?)',[(k,canon(v)) for k,v in summary.items()]+[('archiveSha256',canon(sha(source.read_bytes()))),('databaseSchemaVersion','1')])
            rows=gifts['rows']
            assert len(rows)==gifts['count']==summary['eventGifts']
            assert sum(x['fixedTrainer'] is True for x in rows)==gifts['fixedTrainerCount']==summary['fixedTrainer']
            for x in rows:
                db.execute('INSERT INTO event_gift VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?)', (x['templateId'],x['payloadSha256'],x['generation'],x['species'],x['form'],x['version'],x['shinyPolicy'],x['fixedTrainer'],x['fixedTrainerName'],x['fixedTrainerId'],x['templateOT'],x['templateTID16'],x['templateSID16'],canon(x)))
            for s in summary['games']:
                game=s['game']; d=docs['encounters-'+game+'.json']; rs=d['results']
                assert d['schemaVersion']==1 and d['games']==[game]
                for k in ('requestedQueries','unsupportedQueries','unprocessedQueries','truncatedQueries','candidateCount','complete'):
                    assert d[k]==s[k], (game,k)
                assert d['requestedQueries']==d['unsupportedQueries']+d['unprocessedQueries']+len(rs)
                assert d['candidateCount']==sum(len(r['candidates']) for r in rs)
                assert d['truncatedQueries']==sum(r['truncated'] for r in rs)
                db.execute('INSERT INTO encounter_coverage VALUES(?,?,?,?,?,?,?,?)',(game,d['requestedQueries'],d['unsupportedQueries'],d['unprocessedQueries'],d['truncatedQueries'],d['candidateCount'],d['complete'],canon(s)))
                for i,r in enumerate(rs):
                    t=r['target']; cs=r['candidates']; assert r['count']==len(cs) and r['queryVersion']==game
                    db.execute('INSERT INTO encounter_query VALUES(?,?,?,?,?,?,?)',(game,i,t['species'],t['form'],r['truncated'],len(cs),canon(t)))
                    for j,c in enumerate(cs):
                        raw=canon(c); key=sha((game+'\n'+raw).encode())
                        db.execute('INSERT OR IGNORE INTO encounter_projection VALUES(?,?,?,?,?,?,?)',(key,game,c['species'],c['form'],c['encounterType'],c['shinyPolicy'],raw))
                        db.execute('INSERT INTO encounter_candidate VALUES(?,?,?,?)',(game,i,j,key))
            assert db.execute('SELECT COUNT(*) FROM encounter_candidate').fetchone()[0]==sum(s['candidateCount'] for s in summary['games'])
            if 'gamecube-native.json' in docs:
                if require_ngc_locks:
                    assert all(k in docs['gamecube-native.json'] for k in ('teamCount','npcCount','eReaderCount')), 'Missing NGC lock export'
                import_gamecube(db, docs['gamecube-native.json'], summary)
            if 'gen3-historical-gifts.json' in docs:
                if require_gen3_distributions:
                    assert 'distributionRules' in docs['gen3-historical-gifts.json'], 'Missing Gen3 distribution rules'
                if require_gen3_rng:
                    assert 'specialRng' in docs['gen3-historical-gifts.json'], 'Missing Gen3 RNG audit'
                import_gen3_gifts(db, docs['gen3-historical-gifts.json'], summary, docs.get('gamecube-native.json'))
            if 'gen3-wishmkr-witnesses.json' in docs:
                import_wishmkr_witnesses(db, docs['gen3-wishmkr-witnesses.json'], docs['gen3-historical-gifts.json'], summary)
            if 'gen3-mystry-witnesses.json' in docs:
                import_mystry_witnesses(db, docs['gen3-mystry-witnesses.json'], docs['gen3-historical-gifts.json'], summary)
            if 'gen3-channel-witnesses.json' in docs:
                import_channel_witnesses(db, docs['gen3-channel-witnesses.json'], docs['gen3-historical-gifts.json'], summary)
            if 'gen3-channel-transfer-audit.json' in docs:
                import_channel_transfer(db, docs['gen3-channel-transfer-audit.json'], docs['gen3-historical-gifts.json'], summary)
            if 'gen3-pcjp5-egg-witnesses.json' in docs:
                import_pcjp5_witnesses(db, docs['gen3-pcjp5-egg-witnesses.json'], docs['gen3-historical-gifts.json'], summary)
            if 'gen3-transfer-witnesses.json' in docs:
                import_gen3_transfer_witnesses(db, docs['gen3-transfer-witnesses.json'], docs['gen3-historical-gifts.json'], summary)
            if 'gen3-modern-projection-audit.json' in docs:
                import_gen3_modern_projections(db, docs['gen3-modern-projection-audit.json'], docs['gen3-historical-gifts.json'], summary)
            if 'gen3-ribbon-projection-audit.json' in docs:
                import_gen3_transfer_diagnostics(db, docs['gen3-ribbon-projection-audit.json'], docs['gen3-pcjp-modern-move-diagnostic.json'], docs['gen3-historical-gifts.json'], summary, require_pcjp_selection)
            if 'gen3-memory-ribbon-structural-audit.json' in docs:
                import_memory_ribbon_structure(db, docs['gen3-memory-ribbon-structural-audit.json'], docs['gen3-historical-gifts.json'], summary)
            assert not db.execute('PRAGMA foreign_key_check').fetchall()
            assert db.execute('PRAGMA integrity_check').fetchone()==('ok',)
        tmp.replace(output)
    except BaseException:
        tmp.unlink(missing_ok=True)
        raise


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('archive'); p.add_argument('database')
    p.add_argument('--require-complete', action='store_true', help='Reject partial encounter exports in CI')
    p.add_argument('--require-ngc', action='store_true', help='Require native GameCube source catalog')
    p.add_argument('--require-ngc-locks', action='store_true', help='Require ordered NGC shadow lock export')
    p.add_argument('--require-gen3', action='store_true', help='Require Gen3 historical gift catalog')
    p.add_argument('--require-gen3-distributions', action='store_true', help='Require native Gen3 distribution identity dictionary')
    p.add_argument('--require-gen3-rng', action='store_true', help='Require native Gen3 special RNG audit')
    p.add_argument('--require-wishmkr-witnesses', action='store_true', help='Require nine verified WISHMKR legality witnesses')
    p.add_argument('--require-mystry-witnesses', action='store_true', help='Require all 430 MYSTRY legality witnesses')
    p.add_argument('--require-channel-witnesses', action='store_true', help='Require six CHANNEL witness buckets')
    p.add_argument('--require-pcjp5-witnesses', action='store_true', help='Require 80 PCJP egg and independent hatched projection witnesses')
    p.add_argument('--require-gen3-transfer', action='store_true', help='Require 105 complete historical offline transfer chains')
    p.add_argument('--require-gen3-modern', action='store_true', help='Require complete modern offline projection diagnostics, including failures')
    p.add_argument('--require-gen3-diagnostics', action='store_true', help='Require nonzero native ribbon controls and complete PCJP counterfactual diagnostics')
    p.add_argument('--require-gen3-memory-ribbons', action='store_true', help='Require 76 structural controls and 456 modern memory-ribbon projection observations')
    p.add_argument('--require-pcjp-selection', action='store_true', help='Require source and target candidate-selection diagnostics for every ambiguous PCJP projection')
    p.add_argument('--require-channel-transfer', action='store_true', help='Require all 120 CHANNEL historical states and 144 modern projections')
    a=p.parse_args()
    build(a.archive,a.database,a.require_complete,a.require_ngc,a.require_ngc_locks,a.require_gen3,a.require_gen3_distributions,a.require_gen3_rng,a.require_wishmkr_witnesses,a.require_mystry_witnesses,a.require_channel_witnesses,a.require_pcjp5_witnesses,a.require_gen3_transfer,a.require_gen3_modern,a.require_gen3_diagnostics,a.require_gen3_memory_ribbons,a.require_pcjp_selection,a.require_channel_transfer)
