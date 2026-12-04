"""Audit two CollectionResource Schema V1 snapshots without modifying either."""
import argparse
import json
import sqlite3
from collections import Counter
from contextlib import closing
from pathlib import Path


def read_db(path):
    return sqlite3.connect(Path(path).resolve().as_uri() + '?mode=ro', uri=True)


def audit(old, new):
    with closing(read_db(old)) as a, closing(read_db(new)) as b:
        for db in (a, b):
            if db.execute("SELECT value FROM metadata WHERE key='databaseSchemaVersion'").fetchone() != ('1',):
                raise ValueError('Expected database schema V1')
        def gifts(db):
            return {key: json.loads(raw) for key, raw in db.execute('SELECT template_id, raw_json FROM event_gift')}
        def coverage(db):
            return {game: dict(zip(('requested','unsupported','unprocessed','truncated','candidates','complete'), row))
                    for game, *row in db.execute('SELECT game,requested,unsupported,unprocessed,truncated,candidates,complete FROM encounter_coverage')}
        def candidates(db, game):
            sql = '''SELECT q.target_json, p.raw_json, COUNT(*) FROM encounter_candidate c
            JOIN encounter_query q ON q.game=c.game AND q.ordinal=c.query_ordinal
            JOIN encounter_projection p ON p.id=c.projection_id
            WHERE c.game=? GROUP BY q.target_json,p.raw_json'''
            return Counter({(target, raw): count for target, raw, count in db.execute(sql, (game,))})
        ga, gb = gifts(a), gifts(b)
        common = ga.keys() & gb.keys()
        fields = Counter()
        changed = 0
        for key in common:
            diff = [f for f in ga[key].keys() | gb[key].keys() if ga[key].get(f) != gb[key].get(f) or (f in ga[key]) != (f in gb[key])]
            changed += bool(diff)
            fields.update(diff)
        ca, cb = coverage(a), coverage(b)
        games = {}
        for game in sorted(ca.keys() | cb.keys()):
            x, y = candidates(a, game), candidates(b, game)
            games[game] = {'old': ca.get(game), 'new': cb.get(game), 'exact_added': sum((y-x).values()), 'exact_removed': sum((x-y).values())}
        return {'schemaVersion': 1, 'gifts': {'old': len(ga), 'new': len(gb), 'added': len(gb.keys()-ga.keys()), 'removed': len(ga.keys()-gb.keys()), 'changed': changed, 'changedFields': dict(sorted(fields.items()))}, 'games': games}


if __name__ == '__main__':
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('old'); p.add_argument('new'); p.add_argument('report')
    args = p.parse_args()
    result = audit(args.old, args.new)
    with open(args.report, 'x', encoding='utf-8') as out:
        json.dump(result, out, indent=2, ensure_ascii=False)
        out.write('\n')
