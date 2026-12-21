// Servidor de salas de Myth Rivals.
// En este equipo: node servidor/index.js [dirección en la wifi]   (http://localhost:8125)
// Publicado: el alojamiento indica el puerto con la variable PORT.
const http = require('http');
const { Salas, Fallo } = require('./salas');

const RUTAS = { '/crear': 'crear', '/unirse': 'unirse', '/estado': 'estado', '/salir': 'salir' };

function crearServidor(salas = new Salas()) {
  return http.createServer((req, res) => {
    // El juego se sirve desde otra dirección. No hay cookies ni sesiones: cada petición lleva su clave.
    res.setHeader('Access-Control-Allow-Origin', '*');
    res.setHeader('Access-Control-Allow-Headers', 'Content-Type');
    res.setHeader('Cache-Control', 'no-store');
    const responder = (codigo, datos) => { res.writeHead(codigo, { 'Content-Type': 'application/json' }); res.end(JSON.stringify(datos)); };
    if (req.method === 'OPTIONS') { res.writeHead(204); return res.end(); }
    const accion = RUTAS[req.url];
    if (req.method !== 'POST' || !accion) return responder(req.url === '/' ? 200 : 404, { ok: req.url === '/' });
    let cuerpo = '';
    req.setEncoding('utf8');
    req.on('data', d => { cuerpo += d; if (cuerpo.length > 2000) { cuerpo = ''; req.destroy(); } });
    req.on('end', () => {
      try { responder(200, salas[accion](JSON.parse(cuerpo) || {})); }
      catch (e) {
        if (e instanceof Fallo || e instanceof SyntaxError) return responder(200, { error: e instanceof Fallo ? e.message : 'peticion' });
        console.error(e); responder(500, { error: 'interno' });
      }
    });
  });
}

if (require.main === module) {
  const puerto = process.env.PORT || 8125, host = process.argv[2] || (process.env.PORT ? '0.0.0.0' : '127.0.0.1');
  crearServidor().listen(puerto, host, () => console.log('Salas de Myth Rivals en el puerto ' + puerto));
}
module.exports = { crearServidor };
