"""Regression audit for the WISHMKR evidence importer, using real CI exports."""
import argparse
import copy
import json
import sqlite3
from pathlib import Path

from build_collection_db import import_gen3_gifts, import_wishmkr_witnesses


def audit(directory):
    gen3=json.loads((directory/'gen3-historical-gifts.json').read_text(encoding='utf-8'))
    witness=json.loads((directory/'gen3-wishmkr-witnesses.json').read_text(encoding='utf-8'))
    summary={'sourceCommit':gen3['sourceCommit'],'coreAssembly':gen3['coreAssembly'],'eventGifts':0}
    def run(doc):
        with sqlite3.connect(':memory:') as db:
            db.execute('PRAGMA foreign_keys=ON')
            db.execute('CREATE TABLE metadata(key TEXT PRIMARY KEY,value TEXT NOT NULL)')
            db.execute('CREATE TABLE event_gift(template_id TEXT,generation INTEGER,species INTEGER,form INTEGER,version TEXT,shiny_policy TEXT,fixed_trainer INTEGER,raw_json TEXT)')
            import_gen3_gifts(db,gen3,summary)
            import_wishmkr_witnesses(db,doc,gen3,summary)
            assert db.execute('SELECT COUNT(*) FROM gen3_wishmkr_witness').fetchone()==(9,)
            assert db.execute('PRAGMA foreign_key_check').fetchall()==[]
            assert db.execute('PRAGMA integrity_check').fetchone()==('ok',)
    run(witness)
    print('WISHMKR witness import: 9/9, integrity and foreign keys OK')
    def reject(label, mutate):
        doc=copy.deepcopy(witness)
        mutate(doc)
        try:
            run(doc)
        except (AssertionError, sqlite3.IntegrityError):
            print('Rejected:',label)
        else:
            raise AssertionError('Corrupted witness accepted: '+label)
    cases=[
        ('wrong Core revision',lambda d:d.update(coreRevision='0'*40)),
        ('wrong source commit',lambda d:d.update(sourceCommit='0'*40)),
        ('wrong template',lambda d:d.update(templateId='missing-template')),
        ('missing specimen',lambda d:d['rows'].pop()),
        ('duplicate seed',lambda d:d['rows'].__setitem__(1,copy.deepcopy(d['rows'][0]))),
        ('wrong PID',lambda d:d['rows'][0].update(pid=d['rows'][0]['pid']^1)),
        ('wrong IV32',lambda d:d['rows'][0].update(iV32=d['rows'][0]['iV32']^1)),
        ('wrong nature',lambda d:d['rows'][0].update(nature=0)),
        ('wrong OT',lambda d:d['rows'][0].update(originalTrainerName='ALM')),
        ('wrong TID',lambda d:d['rows'][0].update(tiD16=1)),
        ('wrong SID',lambda d:d['rows'][0].update(siD16=1)),
        ('invalid specimen',lambda d:d['rows'][0].update(valid=False)),
        ('incorrect encounter',lambda d:d['rows'][0].update(exactTemplate=False)),
        ('accepted negative control',lambda d:d['rows'][0].update(negativeAccepted=True)),
    ]
    for label,mutate in cases:
        reject(label,mutate)
    print(f'WISHMKR witness negative import controls: {len(cases)}/{len(cases)} rejected')


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('directory',type=Path)
    audit(p.parse_args().directory)
