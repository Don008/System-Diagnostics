"""Run on the deployment host from the central folder, never in a web request."""
import hashlib,secrets,getpass,json,os,re,sys
from pathlib import Path
os.umask(0o077)
p=Path('private')
p.mkdir(mode=0o700,exist_ok=True)
(p/'tls').mkdir(exist_ok=True)
for name in ('provision','password'):
    if not (p/name).exists():(p/name).write_text(secrets.token_hex(32))
if not (p/'settings.json').exists():(p/'settings.json').write_bytes(Path('settings.example.json').read_bytes())
file=p/'users.json'
users=json.loads(file.read_text()) if file.exists() else {}
if len(sys.argv)!=3:raise SystemExit('accounts.py USER admin|technician|reader|remove')
name,role=sys.argv[1:]
if not re.fullmatch('[a-zA-Z0-9._-]{1,64}',name):raise SystemExit('Invalid username')
if role=='remove':users.pop(name,None)
elif role in ('admin','technician','reader'):
    password=getpass.getpass('New password (at least 16 ASCII characters): ')
    if len(password)<16 or not password.isascii() or password!=getpass.getpass('Repeat password: '):raise SystemExit('Check password')
    salt=secrets.token_bytes(16)
    users[name]=[role,salt.hex(),hashlib.scrypt(password.encode(),salt=salt,n=16384,r=8,p=1).hex()]
else:raise SystemExit('Invalid role')
if not any(v[0]=='admin' for v in users.values()):raise SystemExit('An administrator is required')
tmp=file.with_suffix('.new')
tmp.write_text(json.dumps(users))
tmp.replace(file)
# Compose bind secrets must be readable by container users. Parent stays owner-only.
for f in p.iterdir():
    if f.is_file():f.chmod(0o444)
