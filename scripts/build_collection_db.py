"""Build a lossless catalog snapshot from the CI ZIP using Python stdlib."""
import argparse, hashlib, json, sqlite3, zipfile
from pathlib import Path
from contextlib import closing


def canon(value):
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(',', ':'))


def sha(data):
    return hashlib.sha256(data).hexdigest()


def build(source, output, require_complete=False):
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
    a=p.parse_args()
    build(a.archive,a.database,a.require_complete)
