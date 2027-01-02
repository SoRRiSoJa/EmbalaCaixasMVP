using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Domain.Producao;

namespace EmbalaCaixasMVP.Application.Producao;

/// <summary>Uma etapa com hora prevista, no relógio da fábrica.</summary>
/// <param name="PreparoMinutos">O desta ordem: muda conforme o produto de antes.</param>
/// <param name="Vinha">Máquina de onde a etapa sai, quando a sugestão é trocar.</param>
public sealed record TarefaProgramada(long PedidoId, string Cliente, DateOnly? EntregarAte, bool Urgente, long CaixaId, string Codigo, int Ordem, Operacao Operacoes, DateTime Inicio, DateTime Fim,
    decimal PreparoMinutos, TipoPreparo Preparo, bool Lavagem, bool EmAndamento, string? Vinha);

/// <param name="Correcao">Tempo real sobre o previsto. 1 quando há menos de cinco etapas medidas.</param>
public sealed record MaquinaProgramada(long Id, string Nome, TipoMaquina Tipo, decimal Correcao, IReadOnlyList<TarefaProgramada> Tarefas);

public sealed record ResultadoProgramacao(int Atrasados, decimal AtrasoMinutos, decimal PreparoMinutos, decimal TrabalhoMinutos, DateTime Fim);

/// <param name="NaFila">Quando termina se cada máquina seguir a fila.</param>
public sealed record PedidoProgramado(long PedidoId, string Cliente, DateOnly? EntregarAte, bool Urgente, DateTime NaFila, DateTime Sugerido, bool AtrasaNaFila, bool Atrasa);

/// <summary>Produto que não pode ser programado agora.</summary>
public sealed record ServicoParado(long PedidoId, string Cliente, string Codigo, string Motivo);

/// <param name="SequenciaEm">Quando a sequência em uso foi adotada. Nulo segue a fila.</param>
/// <param name="Avisos">Dados que faltam no cadastro e deixariam a sugestão melhor.</param>
public sealed record ProgramacaoDto(DateTime? SequenciaEm, ResultadoProgramacao Fila, ResultadoProgramacao Sugerida, IReadOnlyList<MaquinaProgramada> Maquinas, IReadOnlyList<PedidoProgramado> Pedidos, IReadOnlyList<ServicoParado> Parados, IReadOnlyList<string> Avisos)
{
    public int Trocas => Maquinas.SelectMany(m => m.Tarefas).Count(t => t.Vinha is not null);
}

/// <summary>A ordem sugerida para cada máquina, calculada agora.</summary>
public sealed record ObterProgramacao : IQuery<ProgramacaoDto>;
/// <summary>Calcula de novo, guarda a ordem e troca as máquinas sugeridas. Não muda a ordem em que os pedidos recebem o estoque.</summary>
public sealed record AdotarSequencia : ICommand<Nada>;
public sealed record VoltarParaFila : ICommand<Nada>;

public sealed class ProgramacaoHandler(ProcessoServico servico, MateriaisServico materiais, IFilaRepository fila, IProcessoRepository processos, ICaixaRepository caixas, IComposicaoRepository composicoes, ITintaRepository tintas, IFerramentaRepository ferramentas,
    IMaquinaRepository maquinas, IParametrosRepository parametros, IRelogio relogio) :
    IRequestHandler<ObterProgramacao, Resultado<ProgramacaoDto>>, IRequestHandler<AdotarSequencia, Resultado<Nada>>, IRequestHandler<VoltarParaFila, Resultado<Nada>>
{
    /// <summary>Com menos etapas medidas que isto, a diferença entre previsto e real não diz nada.</summary>
    private const int MinimoDeEtapas = 5;

    private sealed record Item(PedidoNaFila Pedido, CaixaDto Caixa, ProcessoProduto Processo, IReadOnlyList<EtapaGravada> Atuais, IReadOnlyList<IReadOnlyList<Etapa>> Trocas);
    private sealed record Calculo(Programacao Programacao, IReadOnlyList<Item?> Itens, IReadOnlyList<Servico> Servicos, IReadOnlyList<ServicoParado> Parados, IReadOnlyList<MaquinaNaFila> Maquinas, Expediente Expediente, IReadOnlyList<string> Avisos);

    private async Task<Calculo> CalcularAsync(CancellationToken ct)
    {
        var (naFila, produtos, todas, cadastro) = (await fila.PedidosAsync(ct), (await caixas.ListarAsync(null, true, ct)).ToDictionary(c => c.Id), await servico.MaquinasAsync(ct), await parametros.ObterAsync(ct));
        var faltas = (await fila.FaltasAsync(ct)).Where(f => f.Fardos > f.Reservado).ToLookup(f => f.PedidoId);
        var gravadas = (await processos.ListarAsync([.. naFila.Select(p => p.Id)], ct)).ToLookup(e => (e.PedidoId, e.CaixaId));
        var historico = (await processos.HistoricoAsync(30, ct)).Where(h => h.Etapas >= MinimoDeEtapas && h.PrevistoMinutos > 0).ToDictionary(h => h.MaquinaId, h => Math.Clamp(Math.Round(h.RealMinutos / h.PrevistoMinutos, 2), 0.5m, 3m));
        var recursos = todas.Select(m => new MaquinaNaFila(m.Id, m.PreparoMinutos, m.PreparoParcial, m.LavagemMinutos, historico.GetValueOrDefault(m.Id, 1))).ToList();
        var (tons, daFabrica) = ((await tintas.ListarAsync(true, ct)).ToDictionary(t => t.Id, t => t.Tom), await ferramentas.ListarAsync(null, false, ct));
        var previsao = await materiais.FilaAsync(ct);
        var semPapel = previsao.Papeis.SelectMany(p => p.Pedidos.Where(x => x.Falta > 0).Select(x => (x.PedidoId, Papel: p.Id, Texto: $"faltam {x.Falta} kg do papel {p.Codigo}"))).ToLookup(x => x.PedidoId);
        var papeisDe = (await composicoes.ListarAsync(true, ct)).ToDictionary(c => c.Id, c => c.Camadas.Select(x => x.PapelId).ToHashSet());
        var agora = relogio.Agora.DateTime;
        var (itens, servicos, parados) = (new List<Item?>(), new List<Servico>(), new List<ServicoParado>());

        foreach (var (p, lugar) in naFila.Select((p, i) => (p, i)))
            foreach (var f in faltas[p.Id])
            {
                var (c, falta) = (produtos[f.CaixaId], f.Fardos - f.Reservado);
                var atuais = ProcessoServico.Atuais(gravadas[(p.Id, c.Id)]);
                var x = ProcessoServico.Descrever(c, falta, todas, atuais, true);
                var abertas = x.Etapas.Where(e => e.MaquinaId is not null && e.Registro?.ConcluidaEm is null).ToList();
                var motivo = Motivo(p.Id, c, x);
                // O prazo é ter tudo pronto quando o dia da entrega começa.
                decimal? prazo = p.EntregarAte is { } dia ? cadastro.Expediente.Minutos(agora, dia.ToDateTime(cadastro.ProducaoInicio)) : null;
                List<Passo> agoraPassos = [.. abertas.Where(e => motivo is null || e.Registro is not null).Select(e => Atual(e, atuais.ElementAtOrDefault(e.Ordem - 1)))];
                IReadOnlyList<IReadOnlyList<Etapa>> trocas = motivo is not null ? [] : ProcessoServico.Alternativas(c, falta, todas, atuais, [.. x.Etapas.Where(e => e.Registro is null).Select(e => e.MaquinaId)]);
                var inicio = x.Etapas.LastOrDefault(e => e.Registro is not null)?.Ordem ?? 0;
                if (motivo is not null) parados.Add(new(p.Id, p.Cliente, c.Codigo, motivo));
                itens.Add(new(p, c, x, atuais, trocas));
                servicos.Add(new(p.Id, lugar, p.Urgente, prazo, Montada(c), [agoraPassos, .. trocas.Select(t => (IReadOnlyList<Passo>)[.. agoraPassos.Where(s => s.Ordem <= inicio),
                    .. t.Select((e, i) => (e, Ordem: inicio + i + 1)).Where(y => y.e.MaquinaId is not null).Select(y => new Passo(y.Ordem, y.e.Operacoes, y.e.MaquinaId!.Value, y.e.ProducaoMinutos))])], motivo is not null));
            }

        // Etapa aberta de um pedido que já saiu da fila: a máquina continua ocupada.
        var deFora = (await processos.AbertasAsync(ct)).Where(a => !a.MaquinaLivre && !servicos.Zip(itens).Any(s => s.First.PedidoId == a.PedidoId && s.Second!.Caixa.Id == a.CaixaId)).ToList();
        var dasAbertas = (await processos.ListarAsync([.. deFora.Select(a => a.PedidoId).Distinct()], ct)).ToLookup(e => (e.PedidoId, e.CaixaId));
        foreach (var a in deFora)
        {
            var x = ProcessoServico.Descrever(produtos[a.CaixaId], 0, todas, [.. dasAbertas[(a.PedidoId, a.CaixaId)]], false);
            itens.Add(null);
            servicos.Add(new(a.PedidoId, int.MaxValue, a.Urgente, null, Montada(produtos[a.CaixaId]), [[Atual(x.Etapas.Single(e => e.Ordem == a.Ordem), null)]], true));
        }
        return new(Programador.Programar(servicos, recursos), itens, servicos, parados, recursos, cadastro.Expediente, Avisos());

        Passo Atual(EtapaDto e, EtapaGravada? g)
        {
            var decorrido = e.Registro?.Ate(relogio.Agora.UtcDateTime) ?? 0;
            return e.Registro is null ? new(e.Ordem, e.Operacoes, e.MaquinaId!.Value, e.ProducaoMinutos) : new(e.Ordem, e.Operacoes, e.MaquinaId!.Value, Math.Max(0, e.Minutos - decorrido), g?.MaquinaLivre != true);
        }

        Montagem Montada(CaixaDto c)
        {
            var p = ProcessoServico.Produto(c);
            return new(c.Id, c.Onda, c.ComposicaoId, p.ChapaComprimento, p.ChapaLargura, c.FardoComprimento, c.FardoLargura, [.. c.Tintas.Select(t => new TintaUsada(t.Ordem, t.TintaId, tons[t.TintaId]))],
                [.. daFabrica.Where(f => f.Tipo == TipoFerramenta.FACA && f.Produtos.Contains(c.Id)).Select(f => f.Id)]);
        }

        string? Motivo(long pedido, CaixaDto c, ProcessoProduto x)
        {
            if (x.Etapas.FirstOrDefault(e => e.Problema is not null) is { } e) return $"{e.Operacoes.Nome()}: {e.Problema}";
            bool Falta(Operacao o) => x.Etapas.Any(e => e.Operacoes.HasFlag(o) && e.Registro is null);
            var suas = daFabrica.Where(f => f.Produtos.Contains(c.Id)).ToLookup(f => f.Tipo);
            // Qualquer faca do produto serve; dos clichês, são precisos todos.
            if (Falta(Operacao.CORTE_VINCO) && suas[TipoFerramenta.FACA].Any() && suas[TipoFerramenta.FACA].All(f => f.Situacao == SituacaoFerramenta.MANUTENCAO)) return $"a faca {suas[TipoFerramenta.FACA].First().Codigo} está em manutenção";
            if (Falta(Operacao.IMPRIMIR) && suas[TipoFerramenta.CLICHE].FirstOrDefault(f => f.Situacao == SituacaoFerramenta.MANUTENCAO) is { } cliche) return $"o clichê {cliche.Codigo} está em manutenção";
            return Falta(Operacao.ONDULAR) && c.ComposicaoId is { } id ? semPapel[pedido].FirstOrDefault(f => papeisDe[id].Contains(f.Papel)).Texto : null;
        }

        IReadOnlyList<string> Avisos()
        {
            var lista = new List<string>();
            void Produtos(Func<CaixaDto, bool> falta, string texto) { if (itens.Where(i => i is not null && falta(i.Caixa)).Select(i => i!.Caixa.Codigo).Distinct().Order().ToList() is { Count: > 0 } quais) lista.Add($"{texto}: {string.Join(", ", quais)}."); }
            Produtos(c => c.ComposicaoId is null, "Sem a composição da chapa, o papel não foi conferido nem agrupado");
            Produtos(c => c.CoresImpressao > 0 && c.Tintas.Count == 0, "Sem as tintas no cadastro, a troca de cor não foi considerada");
            Produtos(c => c.Modelo == ModeloCaixa.CORTE_VINCO && !daFabrica.Any(f => f.Tipo == TipoFerramenta.FACA && f.Produtos.Contains(c.Id)), "Sem a faca cadastrada, a situação dela não foi conferida");
            var usadas = itens.Where(i => i is not null).SelectMany(i => i!.Processo.Etapas).Select(e => e.MaquinaId).ToHashSet();
            if (todas.Where(m => usadas.Contains(m.Id) && m.PreparoMinutos > 0 && m.PreparoParcial is null).Select(m => m.Nome).ToList() is { Count: > 0 } quais) lista.Add($"Sem o preparo parcial, agrupar produtos parecidos não rende nada nestas máquinas: {string.Join(", ", quais)}.");
            return lista;
        }
    }

    public async Task<Resultado<ProgramacaoDto>> Handle(ObterProgramacao q, CancellationToken ct)
    {
        var c = await CalcularAsync(ct);
        var (p, agora, nomes) = (c.Programacao, relogio.Agora.DateTime, (await maquinas.ListarAsync(true, ct)).ToDictionary(m => m.Id));
        DateTime Hora(decimal minutos) => c.Expediente.Depois(agora, minutos);
        ResultadoProgramacao Resumir(Agenda a) => new(a.Atrasados, Math.Round(a.Atraso), Math.Round(a.Preparo), Math.Round(a.Trabalho), Hora(a.Fim));
        bool Atrasa(long pedido, decimal fim) => c.Servicos.First(s => s.PedidoId == pedido).Prazo is { } prazo && fim > prazo;
        var tarefas = p.Sugerida.Marcacoes.Where(m => c.Itens[m.Servico] is not null).Select(m =>
        {
            var (i, antes) = (c.Itens[m.Servico]!, p.Caminhos[m.Servico] == 0 ? null : c.Servicos[m.Servico].Caminhos[0].FirstOrDefault(x => (x.Operacoes & m.Passo.Operacoes) != 0));
            return (Maquina: m.Passo.MaquinaId, Tarefa: new TarefaProgramada(i.Pedido.Id, i.Pedido.Cliente, i.Pedido.EntregarAte, i.Pedido.Urgente, i.Caixa.Id, i.Caixa.Codigo, m.Passo.Ordem, m.Passo.Operacoes, Hora(m.Inicio), Hora(m.Fim),
                Math.Round(m.Preparo), m.Tipo, m.Lavagem, m.Passo.Andamento, antes is not null && antes.MaquinaId != m.Passo.MaquinaId ? nomes[antes.MaquinaId].Nome : null));
        }).ToLookup(x => x.Maquina, x => x.Tarefa);
        var pedidos = c.Itens.Where(i => i is not null && p.Sugerida.Fins.ContainsKey(i.Pedido.Id)).Select(i => i!.Pedido).DistinctBy(x => x.Id).Select(x =>
        {
            var (antes, depois) = (p.Atual.Fins[x.Id], p.Sugerida.Fins[x.Id]);
            return new PedidoProgramado(x.Id, x.Cliente, x.EntregarAte, x.Urgente, Hora(antes), Hora(depois), Atrasa(x.Id, antes), Atrasa(x.Id, depois));
        });
        return new ProgramacaoDto(await processos.SequenciaEmAsync(ct), Resumir(p.Atual), Resumir(p.Sugerida),
            [.. nomes.Values.Where(m => tarefas.Contains(m.Id)).Select(m => new MaquinaProgramada(m.Id, m.Nome, m.Tipo, c.Maquinas.First(r => r.Id == m.Id).Correcao, [.. tarefas[m.Id]]))], [.. pedidos], c.Parados, c.Avisos);
    }

    public async Task<Resultado<Nada>> Handle(AdotarSequencia q, CancellationToken ct)
    {
        await fila.TravarAsync(ct);
        var c = await CalcularAsync(ct);
        var marcadas = c.Programacao.Sugerida.Marcacoes.Where(m => !m.Passo.Andamento && c.Itens[m.Servico] is not null).ToList();
        if (marcadas.Count == 0) return Erro.Regra("nada_a_programar", "Não há etapas para pôr em sequência.");
        foreach (var (i, n) in c.Itens.Select((i, n) => (i, n)))
        {
            if (i is null || c.Servicos[n].Parado) continue;
            if (c.Programacao.Caminhos[n] is > 0 and var caminho) await servico.GravarCaminhoAsync(i.Pedido.Id, i.Caixa.Id, i.Atuais, i.Trocas[caminho - 1], ct);
            // Pedido que entrou na fila antes de existir o processo: grava o que a tela mostrava.
            else if (i.Atuais.Count == 0) await servico.RefazerAsync(i.Pedido.Id, i.Caixa, i.Processo.Produzir, [], ct);
        }
        await processos.SequenciarAsync([.. marcadas.Select(m => (c.Itens[m.Servico]!.Pedido.Id, c.Itens[m.Servico]!.Caixa.Id, m.Passo.Ordem))], ct);
        return Nada.Valor;
    }

    public async Task<Resultado<Nada>> Handle(VoltarParaFila q, CancellationToken ct)
    {
        await fila.TravarAsync(ct);
        await processos.SequenciarAsync([], ct);
        return Nada.Valor;
    }
}
