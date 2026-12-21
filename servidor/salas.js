// Salas privadas para jugar 1 contra 1. No conoce las reglas del juego: reparte la misma semilla a los dos
// jugadores y les cruza sus turnos. El turno del rival solo se entrega cuando los dos han enviado el suyo.
const crypto = require('crypto');

const PRESENTE = 6000;          // sin noticias más tiempo que esto: se ha desconectado
const ESPERA = 60000;           // lo que se espera a quien se desconecta a media partida
const ESPERA_INICIO = 180000;   // quien creó la sala puede estar aún en el chat pasando el código
const ESPERA_TURNO = 300000;    // conectado pero sin jugar
const CADUCA = 15 * 60000;      // sala que ya nadie mira
const MAX_SALAS = 2000, MAX_RONDAS = 60;
const TURNO = /^[-0-9];[0-9,]{0,20};[0-9]{2,80};[0-9a-f]{8}$/;

class Fallo extends Error {}

class Salas {
  constructor(ahora = Date.now) { this.ahora = ahora; this.salas = new Map(); }

  crear({ mazo, version }) {
    this.limpiar();
    if (this.salas.size >= MAX_SALAS) throw new Fallo('llena');
    let codigo;
    do codigo = String(crypto.randomInt(100000)).padStart(5, '0'); while (this.salas.has(codigo));
    const t = this.ahora();
    const s = {
      codigo, version: texto(version), semilla: crypto.randomBytes(8).readBigUInt64LE().toString(),
      mazos: [entero(mazo)], claves: [clave()], visto: [t, 0], vuelta: [t, 0],
      rondas: [], turnos: [null, null], enviado: [0, 0], empieza: 0, ganador: -1, motivo: '',
    };
    this.salas.set(codigo, s);
    return { ...this.ver(s, 0, 0), clave: s.claves[0] };
  }

  unirse({ sala, mazo, version }) {
    this.limpiar();
    const s = this.salas.get(texto(sala));
    if (!s) throw new Fallo('no_existe');
    if (s.claves.length === 2) throw new Fallo('ocupada');
    if (s.version !== texto(version)) throw new Fallo('version');
    const t = this.ahora();
    s.mazos.push(entero(mazo)); s.claves.push(clave());
    s.visto[1] = s.vuelta[1] = s.empieza = t;
    return { ...this.ver(s, 1, 0), clave: s.claves[1] };
  }

  /** Cada jugador pregunta más o menos una vez por segundo. Si tiene un turno sin confirmar, lo manda con la pregunta. */
  estado({ sala, clave: c, desde, ronda, turno }) {
    const [s, yo] = this.entrar(sala, c);
    const t = this.ahora(), rival = 1 - yo;
    if (t - s.visto[yo] > PRESENTE) s.vuelta[yo] = t;
    s.visto[yo] = t;
    if (turno && s.empieza && s.ganador < 0 && ronda === s.rondas.length && !s.turnos[yo]) {
      if (typeof turno !== 'string' || !TURNO.test(turno) || s.rondas.length >= MAX_RONDAS) throw new Fallo('turno');
      s.turnos[yo] = turno; s.enviado[yo] = t;
      if (s.turnos[rival]) { s.rondas.push(s.turnos[0] + '|' + s.turnos[1]); s.turnos = [null, null]; }
    }
    // Solo pierde por ausencia quien hace esperar al otro.
    if (s.ganador < 0 && s.turnos[yo] && !s.turnos[rival]) {
      if (this.restante(s, yo) === 0) { s.ganador = yo; s.motivo = 'desconectado'; }
      else if (t - s.enviado[yo] > ESPERA_TURNO) { s.ganador = yo; s.motivo = 'tiempo'; }
    }
    return this.ver(s, yo, entero(desde));
  }

  salir({ sala, clave: c }) {
    const [s, yo] = this.entrar(sala, c);
    if (!s.empieza) this.salas.delete(s.codigo);
    else if (s.ganador < 0) { s.ganador = 1 - yo; s.motivo = 'rendido'; }
    return {};
  }

  entrar(sala, c) {
    const s = this.salas.get(texto(sala)), yo = s ? s.claves.indexOf(texto(c)) : -1;
    if (yo < 0) throw new Fallo('no_existe');
    return [s, yo];
  }

  /** Segundos que le quedan al rival para volver; -1 si está conectado. */
  restante(s, yo) {
    const t = this.ahora(), rival = 1 - yo;
    if (!s.empieza || t - s.visto[rival] <= PRESENTE) return -1;
    const limite = s.visto[rival] <= s.empieza && rival === 0 ? ESPERA_INICIO : ESPERA;
    // Si yo también estuve fuera, la cuenta empieza cuando yo vuelvo.
    return Math.max(0, Math.ceil((limite - (t - Math.max(s.visto[rival], s.vuelta[yo]))) / 1000));
  }

  ver(s, yo, desde) {
    return {
      sala: s.codigo, jugador: yo, semilla: s.semilla, mazos: s.mazos, empezada: s.empieza > 0,
      desde, rondas: s.rondas.slice(desde), pendiente: s.turnos[yo] || '',
      espera: this.restante(s, yo), ganador: s.ganador, motivo: s.motivo,
    };
  }

  limpiar() {
    const t = this.ahora();
    for (const [codigo, s] of this.salas) if (t - Math.max(...s.visto) > CADUCA) this.salas.delete(codigo);
  }
}

const clave = () => crypto.randomBytes(16).toString('hex');
function texto(v) { if (typeof v !== 'string' || v.length > 64) throw new Fallo('peticion'); return v; }
function entero(v) { if (!Number.isInteger(v) || v < 0 || v > 999) throw new Fallo('peticion'); return v; }

module.exports = { Salas, Fallo };
