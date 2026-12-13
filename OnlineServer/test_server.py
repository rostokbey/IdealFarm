import tempfile, threading, unittest, http.client, urllib.parse
from pathlib import Path
from server import Store, Gateway

class GatewayTests(unittest.TestCase):
    def test_accounts(self):
        with tempfile.TemporaryDirectory() as tmp:
            root=Path(tmp); build=root/'build'; (build/'Build').mkdir(parents=True)
            (build/'index.html').write_text('GAME'); (build/'Build'/'game.wasm').write_bytes(b'wasm'); (root/'secret').write_text('secret')
            db=root/'data'/'accounts.sqlite3'; store=Store(db); server=Gateway(0,build,store)
            th=threading.Thread(target=server.serve_forever,daemon=True); th.start()
            def req(method,path,form=None,cookie=None,origin=True):
                c=http.client.HTTPConnection('127.0.0.1',server.server_port,timeout=5)
                headers={}
                if method=='POST':
                    headers['Content-Type']='application/x-www-form-urlencoded'
                    if origin: headers['Origin']=server.origin
                if cookie: headers['Cookie']=cookie
                c.request(method,path,urllib.parse.urlencode(form or {}) if method=='POST' else None,headers)
                r=c.getresponse(); result=r.status,dict(r.getheaders()),r.read(); c.close(); return result
            try:
                self.assertEqual(req('GET','/')[0],200)
                data={'username':'TestFarmer','password':'UniqueTestPassword123'}
                self.assertEqual(req('POST','/register',data,origin=False)[0],403)
                status,headers,_=req('POST','/register',data); self.assertEqual(status,303)
                cookie=headers['Set-Cookie'].split(';')[0]; self.assertIn('HttpOnly',headers['Set-Cookie'])
                self.assertEqual(req('POST','/register',data)[0],400)
                self.assertEqual(req('POST','/login',dict(data,password='WrongPassword123'))[0],401)
                with store.db() as conn:
                    row=conn.execute('SELECT * FROM users').fetchone(); uid=row['id']; self.assertNotEqual(row['password_hash'],data['password'].encode())
                    self.assertEqual(len(row['salt']),16)
                path='/play/'+uid+'/'
                self.assertEqual(req('GET',path+'index.html')[0],303)
                self.assertEqual(req('GET',path+'index.html',cookie=cookie)[2],b'GAME')
                self.assertEqual(req('GET',path+'Build/game.wasm',cookie=cookie)[1]['Content-Type'],'application/wasm')
                self.assertEqual(req('GET','/play/'+'0'*32+'/index.html',cookie=cookie)[0],403)
                self.assertEqual(req('GET',path+'Build/%2e%2e/%2e%2e/secret',cookie=cookie)[0],404)
                self.assertIsNotNone(Store(db).authenticate(data['username'],data['password']))
                self.assertEqual(req('POST','/logout',cookie=cookie)[0],303)
                self.assertEqual(req('GET',path+'index.html',cookie=cookie)[0],303)
                self.assertEqual(req('POST','/login',data)[0],303)
            finally:
                server.shutdown(); server.server_close(); th.join()
if __name__=='__main__': unittest.main()
