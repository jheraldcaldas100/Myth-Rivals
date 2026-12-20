// Sirve builds/web en http://localhost:8123 (solo en este equipo). Uso: node tools/servir-web.js
const http = require('http'), fs = require('fs'), path = require('path');
const root = path.resolve(__dirname, '../builds/web');
const types = { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css', '.png': 'image/png', '.ico': 'image/x-icon', '.wasm': 'application/wasm' };
http.createServer((q, r) => {
  let f;
  try { f = path.join(root, decodeURIComponent(q.url.split('?')[0])); } catch { r.writeHead(400).end(); return; }
  if (f !== root && !f.startsWith(root + path.sep)) { r.writeHead(403).end(); return; }
  if (fs.existsSync(f) && fs.statSync(f).isDirectory()) f = path.join(f, 'index.html');
  if (!fs.existsSync(f)) { r.writeHead(404).end('No existe'); return; }
  r.writeHead(200, { 'Content-Type': types[path.extname(f)] || 'application/octet-stream', 'Cache-Control': 'no-cache' });
  fs.createReadStream(f).pipe(r);
}).listen(8123, '127.0.0.1', () => console.log('http://localhost:8123'));
