'use strict';
const $ = (s, raiz = document) => raiz.querySelector(s), $$ = (s, raiz = document) => [...raiz.querySelectorAll(s)];
const numero = new Intl.NumberFormat('pt-BR', { maximumFractionDigits: 1 });

async function consultar(nome, parametros) {
    const r = await fetch(`/Apoio?${new URLSearchParams({ handler: nome, ...parametros })}`, { headers: { Accept: 'application/json' } });
    const corpo = await r.json().catch(() => null);
    if (!r.ok || !corpo) throw new Error(corpo?.erro ?? 'Não foi possível consultar agora.');
    return corpo;
}

// Confirmação e proteção contra duplo clique.
document.addEventListener('submit', e => {
    const f = e.target;
    if (f.dataset.confirmar && !confirm(f.dataset.confirmar)) { e.preventDefault(); return; }
    if (!('umaVez' in f.dataset)) return;
    if (f.dataset.enviado) { e.preventDefault(); return; }
    f.dataset.enviado = '1';
    const b = $('button:not([type=button])', f);
    if (b) setTimeout(() => { b.disabled = true; if (f.dataset.ocupado) b.textContent = f.dataset.ocupado; });
});
// Voltar pelo navegador traz a página como ficou: libera os botões.
addEventListener('pageshow', e => { if (e.persisted) $$('form[data-enviado]').forEach(f => { delete f.dataset.enviado; $$('button', f).forEach(b => b.disabled = false); }); });

// Pausa por outro motivo precisa dizer qual.
for (const m of $$('[data-motivo]')) m.addEventListener('change', () => { $('[name=observacao]', m.form).required = m.value === 'OUTRO'; });

// No celular, as abas rolam: mostra a da página aberta.
$('.abas [aria-current=page]')?.scrollIntoView({ inline: 'center', block: 'nearest' });

// Leitor de código de barras digita por cima do que estava escrito.
$('[data-selecionar]')?.select();

$('[data-imprimir]')?.addEventListener('click', () => print());

// CEP: preenche o endereço, sem apagar o que o serviço não conhece.
for (const campo of $$('[data-cep]')) {
    const bloco = campo.closest('[data-endereco]'), ajuda = $('small', campo.parentElement);
    let ultimo = campo.value.replace(/\D/g, '');
    campo.addEventListener('input', async () => {
        const cep = campo.value.replace(/\D/g, '').slice(0, 8);
        campo.value = cep.length > 5 ? `${cep.slice(0, 5)}-${cep.slice(5)}` : cep;
        if (cep.length !== 8 || cep === ultimo) return;
        ultimo = cep;
        ajuda.textContent = 'Buscando o endereço…';
        try {
            const e = await consultar('Cep', { cep });
            if (ultimo !== cep) return;
            for (const parte of ['logradouro', 'bairro', 'cidade', 'uf']) if (e[parte]) $(`[data-parte=${parte}]`, bloco).value = e[parte];
            ajuda.textContent = 'Endereço preenchido. Confira e informe o número.';
            $('[data-parte=numero]', bloco).focus();
        } catch (erro) {
            ultimo = '';
            ajuda.textContent = `${erro.message} Você pode preencher à mão.`;
        }
    });
}

// Fardo sugerido pela planificação da caixa.
const formCaixa = $('form[data-caixa]');
if (formCaixa) {
    const c = nome => formCaixa.elements[`Caixa.${nome}`], aviso = $('[data-sugestao]');
    $('[data-sugerir]').addEventListener('click', async () => {
        try {
            const f = await consultar('Fardo', { comprimento: c('Comprimento').value, largura: c('Largura').value, altura: c('Altura').value, onda: c('Onda').value, caixas: c('CaixasPorFardo').value || 0, gramatura: c('Gramatura').value || 0, modelo: c('Modelo').value });
            const br = v => String(v).replace('.', ',');
            c('FardoComprimento').value = br(f.comprimento / 10); c('FardoLargura').value = br(f.largura / 10); c('FardoAltura').value = br(f.altura / 10);
            c('FardoPeso').value = br(f.pesoGramas / 1000); c('Gramatura').value = f.gramatura;
            aviso.textContent = 'Medidas calculadas. Meça um fardo real e corrija se for diferente.';
        } catch (erro) { aviso.textContent = erro.message; }
    });
}

const reais = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' });
const centavos = v => Math.round((v + Number.EPSILON) * 100) / 100;
/** Mesma regra do servidor: "1.234,56", "12.5" e "1.500" (milhar). */
function decimal(texto) {
    let t = texto.replace(/R\$|\s/g, '');
    if (!t) return 0;
    if (t.includes(',') || /^-?\d{1,3}(\.\d{3})+$/.test(t)) t = t.replaceAll('.', '').replace(',', '.');
    return Number(t);
}

// Planejar entregas: soma o que está marcado.
const formPlano = $('form[data-planejar]');
if (formPlano) {
    const somar = () => {
        const marcados = $$('input[name=Pedidos]:checked', formPlano), total = nome => marcados.reduce((s, m) => s + Number(m.dataset[nome]), 0);
        $('[data-soma]', formPlano).textContent = marcados.length ? `${marcados.length} ${marcados.length === 1 ? 'pedido' : 'pedidos'}, ${numero.format(total('volume'))} m³, ${numero.format(total('peso'))} kg` : 'Marque os pedidos que vão sair.';
    };
    formPlano.addEventListener('change', somar);
    somar();
}

// Soma do pedido enquanto a pessoa digita.
const formPedido = $('form[data-pedido]');
if (formPedido) {
    const somar = () => {
        let fardos = 0, volume = 0, peso = 0, produtos = 0, semPreco = false;
        for (const l of $$('tr[data-volume]', formPedido)) {
            const [quantos, preco] = $$('input', l), n = Math.max(0, Math.floor(Number(quantos.value) || 0)), d = l.dataset;
            const unitario = preco.value.trim() ? decimal(preco.value) : d.preco ? Number(d.preco) : NaN;
            if (n) { if (Number.isFinite(unitario)) produtos += centavos(n * d.caixas * unitario); else semPreco = true; }
            fardos += n; volume += n * d.volume / 1e9; peso += n * d.peso / 1000;
            $('[data-total]', l).textContent = !n ? '–' : Number.isFinite(unitario) ? reais.format(centavos(n * d.caixas * unitario)) : 'sem preço';
            $('[data-falta]', l).hidden = n <= Number(d.livre);
            l.classList.toggle('no-pedido', n > 0);
        }
        const desconto = centavos(produtos * (decimal(formPedido.elements['Pedido.Desconto'].value) || 0) / 100), frete = decimal(formPedido.elements['Pedido.Frete'].value) || 0;
        const ipi = centavos((produtos - desconto) * Number(formPedido.dataset.ipi) / 100);
        const linhas = semPreco ? [['Total', 'falta o preço de um produto']] : [['Produtos', produtos], desconto && ['Desconto', -desconto], frete && ['Frete cobrado', frete], ipi && ['IPI estimado', ipi], ['Total', produtos - desconto + frete + ipi]].filter(Boolean);
        $('[data-valores]', formPedido).replaceChildren(...linhas.map(([nome, valor]) => {
            const grupo = document.createElement('div'), dt = document.createElement('dt'), dd = document.createElement('dd');
            [dt.textContent, dd.textContent] = [nome, typeof valor === 'number' ? reais.format(valor) : valor];
            if (nome === 'Total') grupo.className = 'total';
            grupo.append(dt, dd);
            return grupo;
        }));
        $('[data-soma]', formPedido).textContent = fardos ? `${numero.format(fardos)} ${fardos === 1 ? 'fardo' : 'fardos'}, ${numero.format(volume)} m³, ${numero.format(peso)} kg` : 'Nenhum fardo no pedido.';
    };
    formPedido.addEventListener('input', somar);
    somar();
}

// Espera a carga ficar pronta. Desiste depois de dois minutos, para não consultar para sempre.
const espera = $('[data-aguardar]');
if (espera) {
    let vezes = 0;
    const perguntar = async () => {
        try { if ((await consultar('Situacao', { pedido: espera.dataset.aguardar })).pronto) { location.reload(); return; } } catch { /* tenta de novo */ }
        if (++vezes < 80) setTimeout(perguntar, 1500);
        else espera.textContent = 'O cálculo está demorando mais que o normal. Recarregue a página ou calcule agora, abaixo.';
    };
    setTimeout(perguntar, 1000);
}
