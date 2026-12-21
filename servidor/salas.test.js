const test = require('node:test'), assert = require('node:assert');
const { Salas } = require('./salas'), { crearServidor } = require('./index');

const T = n => `-;${n};102030;0000000${n}`;
function partida() {
  const reloj = { t: 1000 }, s = new Salas(() => reloj.t);
  const a = s.crear({ mazo: 0, version: 'v' }), b = s.unirse({ sala: a.sala, mazo: 1, version: 'v' });
  const ver = (x, extra) => s.estado({ sala: a.sala, clave: x.clave, desde: 0, ronda: 0, turno: '', ...extra });
  const pasar = (seg, ...quienes) => { let r; for (let i = 0; i < seg; i++) { reloj.t += 1000; for (const q of quienes) r = ver(q); } return r; };
  return { reloj, s, a, b, ver, pasar };
}

test('los dos reciben la misma partida', () => {
  const { a, b, ver } = partida();
  assert.match(a.sala, /^\d{5}$/);
  assert.equal(a.empezada, false); assert.equal(b.empezada, true); assert.equal(ver(a).empezada, true);
  assert.equal(a.semilla, b.semilla); assert.deepEqual(b.mazos, [0, 1]);
  assert.deepEqual([a.jugador, b.jugador], [0, 1]); assert.notEqual(a.clave, b.clave);
  assert.equal(ver(a).clave, undefined);
});

test('el turno del rival no se ve hasta que ambos han jugado', () => {
  const { a, b, ver } = partida();
  assert.equal(ver(a, { turno: T(1) }).pendiente, T(1));
  const antes = ver(b);
  assert.deepEqual(antes.rondas, []); assert.ok(!JSON.stringify(antes).includes(T(1)));
  assert.deepEqual(ver(b, { turno: T(2) }).rondas, [T(1) + '|' + T(2)]);
  // Un reenvío de la ronda 0 no cuenta como turno de la ronda 1.
  assert.equal(ver(a, { turno: T(1) }).pendiente, '');
  assert.deepEqual(ver(a, { desde: 1 }).rondas, []);
});

test('errores: código, sala ocupada, versión, clave y turno', () => {
  const { s, a, b, ver } = partida();
  const otra = s.crear({ mazo: 0, version: 'v' });
  assert.throws(() => s.unirse({ sala: 'x', mazo: 0, version: 'v' }), /no_existe/);
  assert.throws(() => s.unirse({ sala: a.sala, mazo: 0, version: 'v' }), /ocupada/);
  assert.throws(() => s.unirse({ sala: otra.sala, mazo: 0, version: 'w' }), /version/);
  assert.throws(() => ver({ clave: 'mala' }), /no_existe/);
  assert.throws(() => ver(a, { turno: '<b>|</b>' }), /turno/);
  assert.throws(() => s.crear({ mazo: 'x', version: 'v' }), /peticion/);
  assert.throws(() => s.crear({}), /peticion/);
});

test('quien se desconecta tiene 60 segundos para volver', () => {
  const { a, b, ver, pasar } = partida();
  ver(a); ver(b);
  pasar(2, a, b); ver(a, { turno: T(1) });
  assert.equal(pasar(5, a).espera, -1);
  const r = pasar(20, a); assert.ok(r.espera > 30 && r.espera < 40, r.espera); assert.equal(r.ganador, -1);
  ver(b); assert.equal(ver(a).espera, -1); // volvió
  assert.equal(pasar(55, a).ganador, -1);
  assert.equal(pasar(10, a).ganador, 0);
  assert.equal(ver(b).ganador, 0);
});

test('si se van los dos, el primero en volver no gana de golpe', () => {
  const { reloj, a, b, ver, pasar } = partida();
  pasar(2, a, b); ver(a, { turno: T(1) });
  reloj.t += 300000;
  assert.equal(ver(a).ganador, -1); assert.equal(ver(a).espera, 60);
});

test('no gana por ausencia quien aún no ha jugado su turno', () => {
  const { a, b, pasar } = partida();
  pasar(2, a, b);
  assert.equal(pasar(100, a).ganador, -1);
});

test('quien creó la sala puede tardar en volver del chat', () => {
  const { b, ver, pasar } = partida();
  ver(b, { turno: T(2) });
  assert.equal(pasar(120, b).ganador, -1);
  assert.equal(pasar(70, b).ganador, 1);
});

test('rendirse da la victoria al otro; cancelar borra la sala', () => {
  const { s, a, b, ver } = partida();
  s.salir({ sala: a.sala, clave: b.clave });
  assert.equal(ver(a).ganador, 0); assert.equal(ver(a).motivo, 'rendido');
  const c = s.crear({ mazo: 0, version: 'v' });
  s.salir({ sala: c.sala, clave: c.clave });
  assert.throws(() => s.unirse({ sala: c.sala, mazo: 0, version: 'v' }), /no_existe/);
});

test('las salas olvidadas se borran', () => {
  const { reloj, s, a } = partida();
  reloj.t += 16 * 60000; s.limpiar();
  assert.equal(s.salas.size, 0);
});

test('por la red', async t => {
  const srv = crearServidor(); await new Promise(r => srv.listen(0, r));
  t.after(() => { srv.close(); srv.closeAllConnections(); });
  const url = 'http://localhost:' + srv.address().port;
  const pedir = async (ruta, cuerpo) => (await fetch(url + ruta, { method: 'POST', body: typeof cuerpo === 'string' ? cuerpo : JSON.stringify(cuerpo) })).json();
  const a = await pedir('/crear', { mazo: 0, version: 'v' });
  assert.equal((await pedir('/unirse', { sala: a.sala, mazo: 1, version: 'v' })).jugador, 1);
  assert.equal((await pedir('/unirse', { sala: a.sala, mazo: 1, version: 'v' })).error, 'ocupada');
  for (const malo of ['', '{', 'null', '[]', '7']) assert.equal((await pedir('/estado', malo)).error, 'peticion', malo);
  assert.equal((await fetch(url + '/constructor', { method: 'POST', body: '{}' })).status, 404);
});
