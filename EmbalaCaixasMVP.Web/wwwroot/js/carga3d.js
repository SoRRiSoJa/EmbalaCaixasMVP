// Carga em 3D: girar, separar os fardos, acompanhar o carregamento passo a passo e consultar cada fardo.
import * as T from './three.min.js';

const origem = document.getElementById('dados-carga');
if (origem) iniciar(JSON.parse(origem.textContent));

function iniciar(dados) {
    const $ = s => document.querySelector(s), $$ = s => [...document.querySelectorAll(s)];
    const tela = $('#cena'), M = 0.001; // milímetros para metros
    let desenho;
    try { desenho = new T.WebGLRenderer({ canvas: tela, antialias: true }); }
    catch { $('.sem-3d').hidden = false; tela.hidden = true; $('.controles').hidden = true; return; }

    const cena = new T.Scene();
    cena.background = new T.Color('#dfe4e1');
    cena.add(new T.HemisphereLight('#ffffff', '#a9b0ac', 2.1));
    const sol = new T.DirectionalLight('#ffffff', 1.7);
    sol.position.set(9, 12, 7);
    cena.add(sol);
    const camera = new T.PerspectiveCamera(38, 1, 0.1, 200);
    const orbita = new T.OrbitControls(camera, tela);
    orbita.maxPolarAngle = Math.PI * 0.495;
    orbita.listenToKeyEvents(tela);
    orbita.addEventListener('change', pedir);

    const caixas = new Map(dados.caixas.map(c => [c.id, c]));
    const calmo = matchMedia('(prefers-reduced-motion: reduce)').matches;
    const materiais = lados();
    const branco = new T.Color('#ffffff'), realce = new T.Color('#ffd84a');
    const contorno = new T.LineSegments(new T.EdgesGeometry(new T.BoxGeometry(1, 1, 1)), new T.LineBasicMaterial({ color: '#111' }));
    contorno.visible = false;
    cena.add(contorno);

    let veiculo, fardos = [], grupo, malha, malhaPaletes, visiveis = [];
    const paradas = new Map(dados.paradas.map(p => [p.parada, p]));
    const estado = { porParada: dados.porParada, separar: 0, passo: 0, parede: 0, caixa: null, parada: null, escolhido: null, tocando: null };

    // ------------------------------------------------------------ desenho das faces
    /** Laterais com as chapas empilhadas e a cinta branca; topo liso com a emenda das abas. */
    function lados() {
        const pintar = (l, a, f) => {
            const c = document.createElement('canvas');
            [c.width, c.height] = [l, a];
            f(c.getContext('2d'), l, a);
            const t = new T.CanvasTexture(c);
            t.colorSpace = T.SRGBColorSpace;
            t.anisotropy = 4;
            return new T.MeshLambertMaterial({ map: t });
        };
        const borda = (g, l, a) => { g.strokeStyle = 'rgba(30,22,12,.75)'; g.lineWidth = 5; g.strokeRect(0, 0, l, a); };
        const lateral = pintar(256, 128, (g, l, a) => {
            g.fillStyle = '#f4f1ec'; g.fillRect(0, 0, l, a);
            g.fillStyle = 'rgba(40,28,12,.26)';
            for (let y = 6; y < a; y += 9) g.fillRect(0, y, l, 3);
            g.fillStyle = '#fff'; g.fillRect(l * .47, 0, l * .06, a);
            borda(g, l, a);
        });
        const topo = pintar(256, 256, (g, l, a) => {
            g.fillStyle = '#fff'; g.fillRect(0, 0, l, a);
            g.fillStyle = 'rgba(40,28,12,.3)'; g.fillRect(0, a * .3, l, 2); g.fillRect(0, a * .7, l, 2); g.fillRect(l * .62, 0, 2, a);
            borda(g, l, a);
        });
        return [lateral, lateral, topo, topo, lateral, lateral];
    }

    // ------------------------------------------------------------ veículo
    // O Z da carga cresce da esquerda para a direita de quem está na porta; no three.js esse lado é o Z negativo.
    const paraZ = (z, tamanho = 0) => (veiculo.largura - z - tamanho / 2) * M;

    function bloco(pai, cor, x, y, z, a, b, c) {
        const m = new T.Mesh(new T.BoxGeometry(a, b, c), new T.MeshLambertMaterial({ color: cor }));
        m.position.set(x, y, z);
        pai.add(m);
        return m;
    }

    function montarVeiculo() {
        const g = new T.Group(), c = veiculo.comprimento * M, l = veiculo.largura * M, a = veiculo.altura * M;
        bloco(g, '#59645f', c / 2, -0.06, l / 2, c + 0.06, 0.12, l + 0.06);
        const frente = new T.Mesh(new T.PlaneGeometry(l, a), new T.MeshLambertMaterial({ color: '#ffffff', side: T.DoubleSide }));
        frente.rotation.y = Math.PI / 2;
        frente.position.set(-0.012, a / 2, l / 2);
        g.add(frente);
        const arestas = new T.LineSegments(new T.EdgesGeometry(new T.BoxGeometry(c, a, l)), new T.LineBasicMaterial({ color: '#24302b' }));
        arestas.position.set(c / 2, a / 2, l / 2);
        g.add(arestas);
        const alto = Math.min(a * 0.95, 2.3), fundo = Math.min(1.7, c * 0.42);
        bloco(g, '#1d5c4c', -fundo / 2 - 0.12, alto / 2 - 0.35, l / 2, fundo, alto, l * 0.96);
        bloco(g, '#b9c8c4', -fundo - 0.125, alto * 0.62 - 0.2, l / 2, 0.03, alto * 0.36, l * 0.84);
        const roda = new T.CylinderGeometry(0.42, 0.42, 0.26, 28), pneu = new T.MeshLambertMaterial({ color: '#262d2a' });
        const eixos = [-fundo * 0.55, c - Math.min(0.95, c / 4)];
        if (c > 6) eixos.push(eixos[1] - 1);
        if (c > 12) eixos.push(eixos[1] - 2);
        for (const x of eixos) for (const z of [0.14, l - 0.14]) {
            const r = new T.Mesh(roda, pneu);
            r.rotation.x = Math.PI / 2;
            r.position.set(x, -0.52, z);
            g.add(r);
        }
        const chao = new T.Mesh(new T.PlaneGeometry(c + 30, 34), new T.MeshLambertMaterial({ color: '#d3dad6' }));
        chao.rotation.x = -Math.PI / 2;
        chao.position.set(c / 2, -0.95, l / 2);
        g.add(chao);
        return g;
    }

    function abrir(ordem) {
        parar();
        veiculo = dados.veiculos.find(v => v.ordem === ordem);
        fardos = veiculo.fardos.map(([passo, caixa, parede, nivel, palete, x, y, z, tx, ty, tz, lote, parada, pedido]) => ({ passo, caixa, parede, nivel, palete, x, y, z, tx, ty, tz, lote, parada, pedido }));
        if (grupo) { cena.remove(grupo); grupo.traverse(o => { o.geometry?.dispose(); if (o.material && !Array.isArray(o.material)) o.material.dispose(); o.dispose?.(); }); }
        grupo = montarVeiculo();
        malha = new T.InstancedMesh(new T.BoxGeometry(1, 1, 1), materiais, fardos.length);
        grupo.add(malha);
        malhaPaletes = veiculo.paletes.length ? new T.InstancedMesh(new T.BoxGeometry(1, 1, 1), new T.MeshLambertMaterial({ color: '#a07a4c' }), veiculo.paletes.length) : null;
        if (malhaPaletes) grupo.add(malhaPaletes);
        cena.add(grupo);
        Object.assign(estado, { passo: fardos.length, parede: 0, caixa: null, parada: null, escolhido: null });
        const passo = $('#passo');
        [passo.max, passo.value] = [fardos.length, fardos.length];
        $$('[data-dados]').forEach(s => s.hidden = Number(s.dataset.dados) !== ordem);
        $$('[data-veiculo]').forEach(b => b.setAttribute('aria-pressed', Number(b.dataset.veiculo) === ordem));
        marcar();
        arrumar();
        enquadrar('geral');
        detalhar();
    }

    // ------------------------------------------------------------ posição dos fardos
    const matriz = new T.Matrix4(), giro = new T.Quaternion(), lugar = new T.Vector3(), tamanho = new T.Vector3(), cor = new T.Color();
    const abertura = () => ({ x: 0.7 * estado.separar, y: 0.3 * estado.separar, z: 0.55 * estado.separar });

    function posicionar(f) {
        const s = abertura(), palete = f.palete ? veiculo.paletes.find(p => p[0] === f.palete) : null;
        const meio = z => (z - veiculo.largura / 2) * M;
        // Sobre palete, primeiro os paletes se afastam e depois os fardos de cada um.
        const [baseX, baseZ] = palete ? [palete[2] + palete[4] / 2, palete[3] + palete[5] / 2] : [f.x + f.tx / 2, f.z + f.tz / 2];
        const dentroX = palete ? ((f.x + f.tx / 2) - baseX) * M * s.x : 0, dentroZ = palete ? ((f.z + f.tz / 2) - baseZ) * M * s.z : 0;
        lugar.set((f.x + f.tx / 2) * M + (f.parede - 1) * s.x + dentroX, (f.y + f.ty / 2) * M + (f.nivel - (palete ? 0 : 1)) * s.y, paraZ(f.z, f.tz) - meio(baseZ) * s.z - dentroZ);
        tamanho.set(f.tx * M * .998, f.ty * M * .998, f.tz * M * .998);
    }

    const aparece = f => f.passo <= estado.passo && (!estado.parede || f.parede === estado.parede);

    function arrumar() {
        visiveis = [];
        fardos.forEach((f, i) => {
            posicionar(f);
            const mostra = aparece(f);
            visiveis[i] = mostra;
            if (!mostra) tamanho.set(0, 0, 0);
            malha.setMatrixAt(i, matriz.compose(lugar, giro, tamanho));
            cor.set(estado.porParada ? paradas.get(f.parada).cor : caixas.get(f.caixa).cor);
            if ((estado.caixa && estado.caixa !== f.caixa) || (estado.parada && estado.parada !== f.parada)) cor.lerp(branco, 0.8);
            if (f === estado.escolhido) cor.copy(realce);
            malha.setColorAt(i, cor);
        });
        malha.instanceMatrix.needsUpdate = true;
        malha.instanceColor.needsUpdate = true;
        malha.computeBoundingSphere();
        veiculo.paletes.forEach((p, i) => {
            const [numero, parede, x, z, tx, tz, alto] = p, s = abertura();
            const mostra = fardos.some(f => f.palete === numero && aparece(f));
            lugar.set((x + tx / 2) * M + (parede - 1) * s.x, alto / 2 * M, paraZ(z, tz) - (z + tz / 2 - veiculo.largura / 2) * M * s.z);
            tamanho.set(mostra ? tx * M : 0, mostra ? alto * M : 0, mostra ? tz * M : 0);
            malhaPaletes.setMatrixAt(i, matriz.compose(lugar, giro, tamanho));
        });
        if (malhaPaletes) malhaPaletes.instanceMatrix.needsUpdate = true;
        const e = estado.escolhido;
        contorno.visible = !!e && aparece(e);
        if (contorno.visible) { posicionar(e); contorno.position.copy(lugar); contorno.scale.copy(tamanho).multiplyScalar(1.004); }
        $('#explodir-valor').textContent = `${Math.round(estado.separar * 100)}%`;
        $('#passo-valor').textContent = `${estado.passo} de ${fardos.length}`;
        pedir();
    }

    // ------------------------------------------------------------ câmera
    function enquadrar(vista) {
        const s = abertura(), c = veiculo.comprimento * M, l = veiculo.largura * M, a = veiculo.altura * M;
        const cx = c + (veiculo.paredes - 1) * s.x, niveis = Math.max(1, ...fardos.map(f => f.nivel)), ay = a + (niveis - 1) * s.y, lz = l * (1 + s.z);
        const alvo = new T.Vector3(cx / 2 - (vista === 'porta' ? 0 : 0.4), ay / 2 - 0.35, l / 2);
        const direcao = { geral: [0.8, 0.55, 0.95], porta: [1, 0.12, 0.0001], lado: [0, 0.1, 1], cima: [0.0001, 1, 0.0002] }[vista];
        const v = Math.tan(camera.fov * Math.PI / 360), h = v * camera.aspect;
        const [largo, alto, fundo] = { geral: [(cx + 1.8) * 0.8 + lz * 0.65, ay + 1 + (cx + lz) * 0.32, cx * 0.45], porta: [lz, ay, cx], lado: [cx + 2.2, ay + 0.8, lz], cima: [cx + 2.2, lz, ay] }[vista];
        const distancia = Math.max(largo / 2 / h, alto / 2 / v) * 1.12 + fundo / 2;
        camera.position.copy(alvo).add(new T.Vector3(...direcao).normalize().multiplyScalar(distancia));
        camera.far = distancia + 80;
        camera.updateProjectionMatrix();
        orbita.target.copy(alvo);
        orbita.update();
        $$('[data-vista]').forEach(b => b.setAttribute('aria-pressed', b.dataset.vista === vista));
        pedir();
    }

    let pedido = 0;
    function pedir() { pedido ||= requestAnimationFrame(() => { pedido = 0; desenho.render(cena, camera); }); }

    new ResizeObserver(() => {
        const { clientWidth: l, clientHeight: a } = tela;
        if (!l || !a) return;
        const primeira = camera.aspect === 1;
        desenho.setPixelRatio(Math.min(devicePixelRatio, 2));
        desenho.setSize(l, a, false);
        camera.aspect = l / a;
        camera.updateProjectionMatrix();
        if (primeira) enquadrar('geral');
        pedir();
    }).observe(tela);

    // ------------------------------------------------------------ escolha de um fardo
    let toque;
    tela.addEventListener('pointerdown', e => toque = [e.clientX, e.clientY]);
    tela.addEventListener('pointerup', e => {
        // Arrastar gira; só o clique parado escolhe.
        if (!toque || Math.hypot(e.clientX - toque[0], e.clientY - toque[1]) > 5) return;
        const r = tela.getBoundingClientRect(), raio = new T.Raycaster();
        raio.setFromCamera(new T.Vector2((e.clientX - r.left) / r.width * 2 - 1, 1 - (e.clientY - r.top) / r.height * 2), camera);
        const alvo = raio.intersectObject(malha).find(x => visiveis[x.instanceId]);
        estado.escolhido = alvo ? fardos[alvo.instanceId] : null;
        arrumar();
        detalhar();
    });

    const cm = mm => (mm / 10).toLocaleString('pt-BR', { maximumFractionDigits: 1 });
    function detalhar() {
        const f = estado.escolhido, caixa = f && caixas.get(f.caixa), alvo = $('#escolhido');
        const titulo = document.createElement('h3');
        titulo.textContent = f ? `Fardo do passo ${f.passo}` : 'Fardo';
        if (!f) { const p = document.createElement('p'); p.textContent = 'Clique em um fardo para ver a caixa, o lote e a posição.'; alvo.replaceChildren(titulo, p); return; }
        const lista = document.createElement('dl');
        for (const [nome, valor] of [
            ['Caixa', `${caixa.codigo}, ${caixa.descricao}`], ['Conteúdo', `${caixa.caixasPorFardo} caixas, ${(caixa.peso / 1000).toLocaleString('pt-BR', { maximumFractionDigits: 1 })} kg`], ['Lote', f.lote], ...(dados.porParada ? [['Entrega', `${f.parada}, ${paradas.get(f.parada).cliente}`], ['Pedido', f.pedido]] : []),
            ['Lugar', `parede ${f.parede}, nível ${f.nivel}${f.palete ? `, palete ${f.palete}` : ''}`], ['Da frente', `${cm(f.x)} cm`], ['Da esquerda', `${cm(f.z)} cm`], ['Do piso', `${cm(f.y)} cm`], ['Tamanho', `${cm(f.tx)} × ${cm(f.tz)} × ${cm(f.ty)} cm`]
        ]) {
            const dt = document.createElement('dt'), dd = document.createElement('dd');
            [dt.textContent, dd.textContent] = [nome, valor];
            lista.append(dt, dd);
        }
        alvo.replaceChildren(titulo, lista);
    }

    // ------------------------------------------------------------ comandos
    function marcar() {
        $$('[data-parede]').forEach(b => b.setAttribute('aria-pressed', Number(b.dataset.parede) === estado.parede));
        $$('[data-caixa]').forEach(b => b.setAttribute('aria-pressed', Number(b.dataset.caixa) === estado.caixa));
        $$('[data-parada]').forEach(b => b.setAttribute('aria-pressed', Number(b.dataset.parada) === estado.parada));
    }
    function parar() {
        clearInterval(estado.tocando);
        estado.tocando = null;
        $('#tocar span').textContent = 'Ver o carregamento';
    }

    $$('[data-veiculo]').forEach(b => b.addEventListener('click', () => abrir(Number(b.dataset.veiculo))));
    $$('[data-vista]').forEach(b => b.addEventListener('click', () => enquadrar(b.dataset.vista)));
    $$('[data-parede]').forEach(b => b.addEventListener('click', () => { parar(); estado.parede = Number(b.dataset.parede); estado.passo = fardos.length; $('#passo').value = estado.passo; marcar(); arrumar(); }));
    $$('[data-caixa]').forEach(b => b.addEventListener('click', () => { const id = Number(b.dataset.caixa); estado.caixa = estado.caixa === id ? null : id; marcar(); arrumar(); }));
    $$('[data-parada]').forEach(b => b.addEventListener('click', () => { const n = Number(b.dataset.parada); estado.parada = estado.parada === n ? null : n; marcar(); arrumar(); }));
    $('#cor-por')?.addEventListener('click', e => { estado.porParada = !estado.porParada; e.currentTarget.setAttribute('aria-pressed', estado.porParada); document.querySelector('.bancada').classList.toggle('por-caixa', !estado.porParada); arrumar(); });
    $('#explodir').addEventListener('input', e => { estado.separar = e.target.value / 100; arrumar(); });
    // Só reenquadra ao soltar: mexer na câmera durante o gesto atrapalha.
    $('#explodir').addEventListener('change', () => enquadrar($('[data-vista][aria-pressed=true]')?.dataset.vista ?? 'geral'));
    $('#passo').addEventListener('input', e => { parar(); estado.passo = Number(e.target.value); estado.parede = 0; marcar(); arrumar(); });
    $('#tocar').addEventListener('click', () => {
        if (estado.tocando) { parar(); return; }
        if (estado.passo >= fardos.length) estado.passo = 0;
        estado.parede = 0;
        marcar();
        $('#tocar span').textContent = 'Pausar';
        // Carga grande anda de mais fardos por vez, para terminar em cerca de 20 segundos.
        const ritmo = calmo ? 1000 : 130, salto = Math.max(1, Math.ceil(fardos.length * ritmo / 20000));
        estado.tocando = setInterval(() => {
            estado.passo = Math.min(fardos.length, estado.passo + salto);
            $('#passo').value = estado.passo;
            arrumar();
            if (estado.passo >= fardos.length) parar();
        }, ritmo);
    });
    const bancada = $('#bancada'), cheia = $('#tela-cheia');
    if (!bancada.requestFullscreen) cheia.hidden = true;
    cheia.addEventListener('click', () => document.fullscreenElement ? document.exitFullscreen() : bancada.requestFullscreen());
    document.addEventListener('fullscreenchange', () => cheia.querySelector('span').textContent = document.fullscreenElement ? 'Sair da tela cheia' : 'Tela cheia');

    abrir(dados.escolhido);
}
