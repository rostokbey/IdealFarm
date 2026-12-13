"""Ideal Farm local account gateway. Localhost only; not a production server."""
import argparse
import contextlib
import hashlib
import hmac
import html
import mimetypes
import re
import secrets
import sqlite3
import threading
import time
from collections import deque
from http import cookies
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import parse_qs, unquote, urlsplit

ITERATIONS = 600_000
SESSION_SECONDS = 12 * 60 * 60
COOKIE = 'ideal_session'
NAME = re.compile(r'[A-Za-z0-9_]{3,24}\Z')
TOKEN = re.compile(r'[A-Za-z0-9_-]{43}\Z')
CSS = '''*{box-sizing:border-box}body{margin:0;min-height:100vh;display:grid;place-items:center;background:radial-gradient(ellipse at top,#e6efd5,#b3cc9d 65%,#658862);font:16px system-ui,sans-serif;color:#294735;padding:24px}main{width:min(460px,100%);background:#fffaf0;border:1px solid #d5d7b9;border-radius:24px;padding:32px;box-shadow:0 18px 55px #29473533}h1{font-size:34px;margin:8px 0}p{line-height:1.55;color:#52664c}small{display:block;color:#52664c;line-height:1.5}label{display:block;font-weight:600;margin:14px 0 6px}input{width:100%;padding:12px;border:1px solid #b5c5a7;border-radius:10px;background:white;font:inherit}button,.btn{display:block;width:100%;padding:13px;margin-top:18px;background:#356744;color:white;border:0;border-radius:10px;text-align:center;text-decoration:none;font:600 16px system-ui;cursor:pointer}.alt{background:#e6ead8;color:#294735}.msg{background:#f7e7c9;border-radius:10px;padding:12px;color:#633b22}a{color:#356744}hr{border:0;border-top:1px solid #d5d7b9;margin:22px 0}.brand{letter-spacing:2px;font-size:12px;font-weight:bold;color:#58784c}'''

class Store:
    def __init__(self, path):
        self.path = path
        path.parent.mkdir(parents=True, exist_ok=True)
        with self.db() as db:
            db.execute('PRAGMA journal_mode=WAL')
            db.executescript('''CREATE TABLE IF NOT EXISTS users(id TEXT PRIMARY KEY, username TEXT NOT NULL COLLATE NOCASE UNIQUE, salt BLOB NOT NULL, password_hash BLOB NOT NULL, created_at INTEGER NOT NULL); CREATE TABLE IF NOT EXISTS sessions(token_hash TEXT PRIMARY KEY, user_id TEXT NOT NULL REFERENCES users(id) ON DELETE CASCADE, expires INTEGER NOT NULL); CREATE INDEX IF NOT EXISTS session_expiry ON sessions(expires);''')
    @contextlib.contextmanager
    def db(self):
        conn = sqlite3.connect(self.path, timeout=10)
        conn.row_factory = sqlite3.Row
        try:
            conn.execute('PRAGMA foreign_keys=ON')
            with conn:
                yield conn
        finally:
            conn.close()
    @staticmethod
    def derive(password, salt):
        return hashlib.pbkdf2_hmac('sha256', password.encode('utf-8'), salt, ITERATIONS)
    def register(self, username, password):
        if not NAME.fullmatch(username) or not 10 <= len(password) <= 128:
            return False
        salt = secrets.token_bytes(16)
        digest = self.derive(password, salt)
        try:
            with self.db() as db:
                db.execute('INSERT INTO users VALUES(?,?,?,?,?)', (secrets.token_hex(16), username, salt, digest, int(time.time())))
            return True
        except sqlite3.IntegrityError:
            return False
    def authenticate(self, username, password):
        if not NAME.fullmatch(username) or not 10 <= len(password) <= 128:
            return None
        with self.db() as db:
            row = db.execute('SELECT * FROM users WHERE username=?', (username,)).fetchone()
        actual = self.derive(password, row['salt'] if row else bytes(16))
        if row and hmac.compare_digest(actual, row['password_hash']):
            return row
        return None
    @staticmethod
    def hash_token(token):
        return hashlib.sha256(token.encode('ascii')).hexdigest()
    def issue(self, user_id):
        token = secrets.token_urlsafe(32)
        now = int(time.time())
        with self.db() as db:
            db.execute('DELETE FROM sessions WHERE expires<=?', (now,))
            db.execute('INSERT INTO sessions VALUES(?,?,?)', (self.hash_token(token), user_id, now + SESSION_SECONDS))
        return token
    def user(self, token):
        if not TOKEN.fullmatch(token):
            return None
        with self.db() as db:
            return db.execute('SELECT u.id,u.username FROM sessions s JOIN users u ON u.id=s.user_id WHERE s.token_hash=? AND s.expires>?', (self.hash_token(token), int(time.time()))).fetchone()
    def revoke(self, token):
        if TOKEN.fullmatch(token):
            with self.db() as db:
                db.execute('DELETE FROM sessions WHERE token_hash=?', (self.hash_token(token),))

class Gateway(ThreadingHTTPServer):
    daemon_threads = True
    def __init__(self, port, build, store):
        self.build, self.store = build.resolve(), store
        self.attempts, self.rate_lock = deque(), threading.Lock()
        super().__init__(('127.0.0.1', port), Handler)
        self.origin = f'http://127.0.0.1:{self.server_port}'
    def allow_attempt(self):
        with self.rate_lock:
            now = time.monotonic()
            while self.attempts and self.attempts[0] <= now - 60:
                self.attempts.popleft()
            if len(self.attempts) >= 12:
                return False
            self.attempts.append(now)
            return True

class Handler(BaseHTTPRequestHandler):
    server_version = 'IdealFarmLocal/1.0'
    sys_version = ''
    def setup(self):
        super().setup()
        self.connection.settimeout(15)
    def log_message(self, fmt, *args):
        # No URLs, usernames, tokens or form bodies in logs.
        print(f'{time.strftime("%H:%M:%S")} HTTP request', flush=True)
    def valid_host(self):
        return self.headers.get('Host') == f'127.0.0.1:{self.server.server_port}'
    def session_token(self):
        c = cookies.SimpleCookie()
        try:
            c.load(self.headers.get('Cookie', ''))
            return c[COOKIE].value if COOKIE in c else ''
        except cookies.CookieError:
            return ''
    def headers_common(self):
        self.send_header('Cache-Control', 'no-store')
        self.send_header('X-Content-Type-Options', 'nosniff')
        self.send_header('Referrer-Policy', 'no-referrer')
        self.send_header('X-Frame-Options', 'DENY')
    def cookie(self, token='', age=0):
        # HTTP only on localhost. Production requires HTTPS + Secure cookies.
        self.send_header('Set-Cookie', f'{COOKIE}={token}; Path=/; Max-Age={age}; HttpOnly; SameSite=Strict')
    def redirect(self, path, token=None):
        self.send_response(303)
        self.headers_common()
        self.send_header('Location', path)
        if token is not None:
            self.cookie(token, SESSION_SECONDS if token else 0)
        self.send_header('Content-Length', '0')
        self.end_headers()
    def page(self, body, status=200):
        data = ('<!doctype html><html lang="tr"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>İdeal Çiftlik | Hesap</title><style>'+CSS+'</style><main><div class="brand">ROSTOK GAMES · YEREL BETA</div><h1>🌱 İdeal Çiftlik</h1>'+body+'</main></html>').encode('utf-8')
        self.send_response(status)
        self.headers_common()
        self.send_header('Content-Security-Policy', "default-src 'none'; style-src 'unsafe-inline'; form-action 'self'; base-uri 'none'; frame-ancestors 'none'")
        self.send_header('Content-Type','text/html; charset=utf-8')
        self.send_header('Content-Length', str(len(data)))
        self.end_headers()
        if self.command != 'HEAD': self.wfile.write(data)
    def form(self, register=False, message='', status=200):
        title = 'Yeni hesap oluştur' if register else 'Çiftliğine giriş yap'
        action = '/register' if register else '/login'
        other = '<a href="/">Zaten hesabım var</a>' if register else '<a href="/register">Yeni hesap oluştur</a>'
        msg = f'<p class="msg">{html.escape(message)}</p>' if message else ''
        self.page(f'<p>{title}</p>{msg}<form method="post" action="{action}"><label for="username">Kullanıcı adı</label><input id="username" name="username" required minlength="3" maxlength="24" pattern="[A-Za-z0-9_]+" autocomplete="username"><label for="password">Şifre</label><input id="password" name="password" type="password" required minlength="10" maxlength="128" autocomplete="{"new-password" if register else "current-password"}"><small>3–24 harf/rakam/alt çizgi, en az 10 karakter şifre.</small><button>{title}</button></form><hr>{other}<p><small>Yerel test: gerçek para ve merkezi çiftlik kayıtları kapalı.</small></p>', status)
    def do_HEAD(self): self.do_GET()
    def do_GET(self):
        if not self.valid_host(): return self.send_error(403)
        path = urlsplit(self.path).path
        user = self.server.store.user(self.session_token())
        if path == '/':
            if not user: return self.form()
            return self.page(f'<p>Hoş geldin, <strong>{html.escape(user["username"])}</strong>.</p><a class="btn" href="/play/{user["id"]}/index.html">Çiftliğe gir</a><form method="post" action="/logout"><button class="alt">Çıkış yap</button></form><hr><small>Hesabın merkezi veritabanında. Oyun ilerlemesi hâlâ tarayıcıda yerel tutulur. Bu testte gerçek para ve çok oyunculu ticaret kapalıdır.</small>')
        if path == '/register':
            return self.redirect('/') if user else self.form(True)
        match = re.fullmatch(r'/play/([0-9a-f]{32})/(.*)', path)
        if not match: return self.send_error(404)
        if not user: return self.redirect('/')
        if not hmac.compare_digest(user['id'], match.group(1)): return self.send_error(403)
        relative = unquote(match.group(2)) or 'index.html'
        parts = relative.split('/')
        if any(p in ('', '.', '..') or '\\' in p or ':' in p or p.startswith('.') for p in parts): return self.send_error(404)
        if relative != 'index.html' and parts[0] not in ('Build','TemplateData','StreamingAssets'): return self.send_error(404)
        try:
            file = (self.server.build / relative).resolve()
            if not file.is_relative_to(self.server.build) or not file.is_file(): return self.send_error(404)
            with file.open('rb') as stream:
                self.send_response(200)
                self.headers_common()
                mime = 'application/wasm' if file.suffix == '.wasm' else mimetypes.guess_type(file.name)[0] or 'application/octet-stream'
                self.send_header('Content-Type', mime)
                self.send_header('Content-Length', str(file.stat().st_size))
                self.end_headers()
                if self.command != 'HEAD':
                    import shutil
                    shutil.copyfileobj(stream, self.wfile)
        except (BrokenPipeError, ConnectionResetError): pass
    def do_POST(self):
        if not self.valid_host() or self.headers.get('Origin') != self.server.origin: return self.send_error(403)
        path = urlsplit(self.path).path
        if path not in ('/login','/register','/logout'): return self.send_error(404)
        if self.headers.get_content_type() != 'application/x-www-form-urlencoded': return self.send_error(415)
        try:
            length = int(self.headers.get('Content-Length','0'))
            if not 0 <= length <= 4096: return self.send_error(413)
            form = parse_qs(self.rfile.read(length).decode('utf-8'), max_num_fields=8)
        except (ValueError, UnicodeError): return self.send_error(400)
        token = self.session_token()
        if path == '/logout':
            self.server.store.revoke(token)
            return self.redirect('/', '')
        if not self.server.allow_attempt(): return self.form(path=='/register','Çok fazla deneme. Bir dakika sonra tekrar dene.',429)
        username = form.get('username',[''])[0].strip()
        password = form.get('password',[''])[0]
        if path == '/register' and not self.server.store.register(username,password):
            return self.form(True,'Hesap oluşturulamadı. Kullanıcı adı veya şifre kurallarını kontrol et.',400)
        user = self.server.store.authenticate(username,password)
        if not user: return self.form(False,'Kullanıcı adı veya şifre hatalı.',401)
        self.server.store.revoke(token)
        return self.redirect('/',self.server.store.issue(user['id']))

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--build',type=Path,required=True)
    parser.add_argument('--db',type=Path,required=True)
    parser.add_argument('--port',type=int,default=8766)
    args=parser.parse_args()
    if not (args.build/'index.html').is_file() or not (args.build/'Build').is_dir(): parser.error('Unity Web build missing')
    store=Store(args.db.resolve())
    with Gateway(args.port,args.build,store) as server:
        print('IDEAL FARM ACCOUNTS READY',flush=True)
        print(f'URL: {server.origin}/\nDatabase: {args.db}\nBuild: {args.build}\nLocalhost only. Stop: Ctrl+C',flush=True)
        try: server.serve_forever()
        except KeyboardInterrupt: pass
if __name__=='__main__': main()
