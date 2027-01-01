"""Stream a pinned archive to psql. No credentials, network calls or app startup."""
import csv
import hashlib
import json
import re
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
SOURCES = json.loads((HERE / 'sources.json').read_text())


def sql(statement):
    print(statement, flush=True)


def load(root):
    sql("""\\set ON_ERROR_STOP on
BEGIN;
CREATE SCHEMA history_v570;
SET LOCAL search_path = history_v570, pg_catalog;
CREATE TABLE sources (source text primary key, file_name text, sha256 text, rows bigint);
""")
    for name, (filename, expected) in SOURCES.items():
        print('Checking', filename, file=sys.stderr)
        with (root / filename).open('rb') as stream:
            digest = hashlib.sha256()
            for block in iter(lambda: stream.read(1048576), b''):
                digest.update(block)
            if digest.hexdigest() != expected:
                raise ValueError('Checksum mismatch: ' + filename)
            stream.seek(0)
            columns = next(csv.reader([stream.readline().decode('utf-8-sig')]))
            if not all(re.fullmatch('[a-zA-Z][a-zA-Z_0-9]*', c) for c in columns):
                raise ValueError('Unexpected column')
            fields = ','.join(c + ' text' for c in columns)
            sql(f'CREATE TABLE raw_{name} (ref bigint GENERATED ALWAYS AS IDENTITY (START 2), {fields});')
            sql(f'COPY raw_{name} ({",".join(columns)}) FROM STDIN WITH (FORMAT csv);')
            check = hashlib.sha256()
            stream.seek(0)
            check.update(stream.readline())
            for block in iter(lambda: stream.read(1048576), b''):
                sys.stdout.buffer.write(block)
                check.update(block)
            if digest.digest() != check.digest():
                raise ValueError('File changed during COPY')
            sql(r'\.')
            sql(f"INSERT INTO sources SELECT '{name}', '{filename}', '{expected}', count(*) FROM raw_{name};")
    sql("COMMIT;")  # The private staging database can be retried without copying the inputs again.


def normalize():
    sql("\\set ON_ERROR_STOP on")
    sql("BEGIN; SET LOCAL search_path = history_v570, pg_catalog;")
    sql((HERE / 'normalize.sql').read_text())
    sql((HERE / 'check.sql').read_text())
    sql('COMMIT;')


if __name__ == '__main__':
    if sys.argv[1] != "--normalize":
        load(Path(sys.argv[1]))
    normalize()
