"""Portable COPY archive. Restore only into a newly created database."""
import argparse,hashlib,json,os,re,zipfile
from pathlib import Path
from psycopg import sql
from store import db

tables='devices scans audit prices purchases alarms outbox computer_bindings'.split()
schema=Path(__file__).with_name('schema.sql').read_bytes()
def backup(path):
    with db() as c,zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED) as z:
        c.execute('set transaction isolation level repeatable read read only')
        meta={'schema':hashlib.sha256(schema).hexdigest(),'counts':{}}
        for t in tables:
            meta['counts'][t]=c.execute('select count(*) n from '+t).fetchone()['n']
            with z.open(t,'w',force_zip64=True) as f,c.cursor().copy('COPY '+t+' TO STDOUT') as stream:
                for line in stream:f.write(line)
        z.writestr('manifest.json',json.dumps(meta))
    return meta
def restore(path,name):
    if not re.fullmatch('diagnostics_restore_[a-z0-9_]{1,40}',name):raise ValueError('Use a new diagnostics_restore_ name')
    with zipfile.ZipFile(path) as z:
        meta=json.loads(z.read('manifest.json'))
        if z.testzip() or meta['schema']!=hashlib.sha256(schema).hexdigest():raise ValueError('Check archive integrity or schema version')
        with db() as c:
            c.autocommit=True
            c.execute(sql.SQL('CREATE DATABASE {}').format(sql.Identifier(name)))
        with db(name) as c:
            c.execute(schema.decode())
            for t in tables:
                with z.open(t) as f,c.cursor().copy('COPY '+t+' FROM STDIN') as stream:
                    while chunk:=f.read(1024**2):stream.write(chunk)
                if c.execute('select count(*) n from '+t).fetchone()['n']!=meta['counts'][t]:raise ValueError(t)
            c.execute("select setval('outbox_id_seq',coalesce(max(id),0)+1,false) from outbox")
    return meta
if __name__=='__main__':
    os.umask(0o077)
    cli=argparse.ArgumentParser()
    cli.add_argument('archive')
    cli.add_argument('--restore-new')
    args=cli.parse_args()
    print(restore(args.archive,args.restore_new) if args.restore_new else backup(args.archive))
