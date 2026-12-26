# /// script
# dependencies = ["websockets>=14,<17"]
# ///
import os,subprocess,time,json,threading,io,zipfile
from pathlib import Path
from http.server import BaseHTTPRequestHandler,HTTPServer
from websockets.sync.server import serve
root=Path(__file__).resolve().parent
def mock_release_zip():
 buf=io.BytesIO()
 with zipfile.ZipFile(buf,'w',zipfile.ZIP_DEFLATED) as z:
  z.writestr('Mochi.exe',b'NEW-MOCHI-EXE-9.9.9')
  z.writestr('WINDOWS.md',b'release 9.9.9')
 return buf.getvalue()
RELEASE_ZIP=mock_release_zip()
class API(BaseHTTPRequestHandler):
 def do_HEAD(self):
  if self.path=='/demo/mochi-rl/releases/latest':
   self.send_response(302)
   self.send_header('Location','http://127.0.0.1:18896/demo/mochi-rl/releases/tag/v9.9.9')
   self.end_headers()
  else:
   self.send_response(404)
   self.end_headers()
 def do_GET(self):
  if self.path=='/repos/demo/mochi-rl/releases/latest':
   self.send_response(403)
   self.end_headers()
   self.wfile.write(b'{"message":"API rate limit exceeded"}')
  elif self.path=='/repos/demo/mochi/releases/latest':
   payload=json.dumps({
    'tag_name':'v9.9.9',
    'html_url':'https://github.com/demo/mochi/releases/tag/v9.9.9',
    'body':'mock update notes',
    'assets':[{'name':'Mochi-Windows.zip','browser_download_url':'http://127.0.0.1:18896/download/Mochi-Windows.zip','size':len(RELEASE_ZIP)}]
   }).encode('utf-8')
   self.send_response(200)
   self.send_header('Content-Type','application/json')
   self.send_header('Content-Length',str(len(payload)))
   self.end_headers()
   self.wfile.write(payload)
  elif self.path=='/download/Mochi-Windows.zip':
   self.send_response(200)
   self.send_header('Content-Type','application/zip')
   self.send_header('Content-Length',str(len(RELEASE_ZIP)))
   self.end_headers()
   self.wfile.write(RELEASE_ZIP)
  else:
   self.send_response(404)
   self.end_headers()
 def do_POST(self):
  assert self.path=='/v1/chat/completions'
  assert self.headers['Authorization']=='Bearer fake'
  body=json.loads(self.rfile.read(int(self.headers['Content-Length'])))
  assert body['model']=='mock' and body['messages'][-1]['content']=='hi'
  self.send_response(200)
  self.end_headers()
  self.wfile.write(b'{"choices":[{"message":{"content":"pong"}}]}')
def gateway(ws):
 assert ws.request.path=='/ws'
 assert json.loads(ws.recv())['turns']
 ws.send('{"type":"ready","turns":true}')
 assert ws.recv()==bytes(3200)
 ws.send(json.dumps(dict(type='partial',text='打开')))
 ws.send(json.dumps(dict(type='final',text='打开画图')))
with serve(gateway,"127.0.0.1",18895) as speech, HTTPServer(('127.0.0.1',18896),API) as api:
 for srv in (api,speech):threading.Thread(target=srv.serve_forever,daemon=True).start()
 p=subprocess.Popen(['node',str(root/'relay.mjs')],env=dict(os.environ,PORT='17888'))
 try:
  time.sleep(.6)
  assert p.poll() is None
  subprocess.run([str(root/'dist'/'Test.exe')],check=True,timeout=60)
 finally:
  p.terminate()
  api.shutdown()
  speech.shutdown()
