using EmbalaCaixasMVP.Application.Cadastros;

namespace EmbalaCaixasMVP.Application.Privacidade;

public enum TipoRegistroPrivacidade
{
    COPIA,
    EXCLUSAO,
    ANONIMIZACAO,
    /// <summary>Login de quem saiu da empresa trocado por um número.</summary>
    USUARIO
}

/// <summary>O que o aviso de privacidade mostra a qualquer pessoa, sem entrar no sistema.</summary>
public sealed record AvisoPrivacidade
{
    public string Empresa { get; init; } = "";
    public string? Endereco { get; init; }
    public string? Encarregado { get; init; }
    public string? Contato { get; init; }
    public string? Complemento { get; init; }
    public int RetencaoMeses { get; init; } = 60;
}

/// <summary>Cliente sem pedido aberto e sem movimento há mais tempo do que o prazo de guarda.</summary>
public sealed record ClienteVencido
{
    public long Id { get; init; }
    public string Nome { get; init; } = "";
    public string Cidade { get; init; } = "";
    public string Uf { get; init; } = "";
    public int Pedidos { get; init; }
    public DateTime UltimoMovimento { get; init; }
}

public sealed record RegistroPrivacidade
{
    public TipoRegistroPrivacidade Tipo { get; init; }
    public long Referencia { get; init; }
    public string Usuario { get; init; } = "";
    public DateTime OcorridoEm { get; init; }
}

public sealed record PrivacidadeDto(AvisoPrivacidade Aviso, IReadOnlyList<ClienteVencido> Vencidos, int TotalVencidos, IReadOnlyList<RegistroPrivacidade> Registros);

public sealed record ItemCopiado(string Codigo, string Descricao, int Fardos, int CaixasPorFardo, decimal? PrecoUnitario);

public sealed record PedidoCopiado
{
    public long Id { get; init; }
    public StatusPedido Status { get; init; }
    public DateTime CriadoEm { get; init; }
    public DateOnly? EntregarAte { get; init; }
    public DateTime? ExpedidoEm { get; init; }
    public DateTime? EntregueEm { get; init; }
    public string? Observacao { get; init; }
    public IReadOnlyList<ItemCopiado> Itens { get; init; } = [];
}

/// <summary>Tudo o que o sistema guarda sobre um cliente, para entregar a ele.</summary>
public sealed record CopiaDados(AvisoPrivacidade Controlador, DateTime GeradaEm, long Cliente, DateTime ClienteDesde, ClienteDados Cadastro, decimal? Latitude, decimal? Longitude, IReadOnlyList<PedidoCopiado> Pedidos);

public sealed record SituacaoCliente
{
    public DateTime CriadoEm { get; init; }
    public bool Anonimizado { get; init; }
    public int Pedidos { get; init; }
    public int Abertos { get; init; }
}

public interface IPrivacidadeRepository
{
    Task<AvisoPrivacidade> AvisoAsync(CancellationToken ct);
    Task SalvarAsync(SalvarPrivacidade c, CancellationToken ct);
    Task<(IReadOnlyList<ClienteVencido> Lista, int Total)> VencidosAsync(int meses, CancellationToken ct);
    Task<IReadOnlyList<RegistroPrivacidade>> RegistrosAsync(CancellationToken ct);
    /// <summary>Trava o cadastro: nenhum pedido novo entra enquanto os dados são apagados.</summary>
    Task<SituacaoCliente?> TravarClienteAsync(long id, CancellationToken ct);
    Task<IReadOnlyList<PedidoCopiado>> PedidosAsync(long clienteId, CancellationToken ct);
    Task ExcluirClienteAsync(long id, CancellationToken ct);
    Task AnonimizarClienteAsync(long id, CancellationToken ct);
    Task<bool> AnonimizarUsuarioAsync(long id, CancellationToken ct);
    Task RegistrarAsync(TipoRegistroPrivacidade tipo, long referencia, long usuarioId, CancellationToken ct);
}

public sealed record ObterAviso : IQuery<AvisoPrivacidade>;
public sealed record ObterPrivacidade : IQuery<PrivacidadeDto>;
public sealed record SalvarPrivacidade(string? Encarregado, string? Contato, string? Complemento, int RetencaoMeses) : ICommand<Nada>;
/// <summary>É comando porque deixa registro de quem gerou a cópia.</summary>
public sealed record CopiarDados(long ClienteId) : ICommand<CopiaDados>;
/// <summary>Apaga o cadastro sem pedidos. Com pedidos, tira dele o que identifica a pessoa.</summary>
public sealed record EliminarDados(long ClienteId) : ICommand<TipoRegistroPrivacidade>;
public sealed record AnonimizarUsuario(long Id) : ICommand<Nada>;

public sealed class SalvarPrivacidadeValidator : AbstractValidator<SalvarPrivacidade>
{
    public SalvarPrivacidadeValidator()
    {
        RuleFor(c => c.Encarregado).MaximumLength(120).WithName("Encarregado");
        RuleFor(c => c.Contato).MaximumLength(160).WithName("Contato");
        RuleFor(c => c.Contato).NotEmpty().WithMessage("Informe um e-mail ou telefone para os pedidos sobre dados pessoais.");
        RuleFor(c => c.Complemento).MaximumLength(1000).WithName("Complemento do aviso");
        RuleFor(c => c.RetencaoMeses).InclusiveBetween(1, 240).WithName("Prazo de guarda (meses)");
    }
}

public sealed class PrivacidadeHandler(IPrivacidadeRepository dados, IClienteRepository clientes, IUsuarioAtual usuario, IRelogio relogio) :
    IRequestHandler<ObterAviso, Resultado<AvisoPrivacidade>>, IRequestHandler<ObterPrivacidade, Resultado<PrivacidadeDto>>, IRequestHandler<SalvarPrivacidade, Resultado<Nada>>,
    IRequestHandler<CopiarDados, Resultado<CopiaDados>>, IRequestHandler<EliminarDados, Resultado<TipoRegistroPrivacidade>>, IRequestHandler<AnonimizarUsuario, Resultado<Nada>>
{
    public async Task<Resultado<AvisoPrivacidade>> Handle(ObterAviso q, CancellationToken ct) => await dados.AvisoAsync(ct);

    public async Task<Resultado<PrivacidadeDto>> Handle(ObterPrivacidade q, CancellationToken ct)
    {
        var aviso = await dados.AvisoAsync(ct);
        var (lista, total) = await dados.VencidosAsync(aviso.RetencaoMeses, ct);
        return new PrivacidadeDto(aviso, lista, total, await dados.RegistrosAsync(ct));
    }

    public async Task<Resultado<Nada>> Handle(SalvarPrivacidade c, CancellationToken ct)
    {
        await dados.SalvarAsync(c, ct);
        return Nada.Valor;
    }

    public async Task<Resultado<CopiaDados>> Handle(CopiarDados c, CancellationToken ct)
    {
        if (await dados.TravarClienteAsync(c.ClienteId, ct) is not { } situacao || await clientes.ObterAsync(c.ClienteId, ct) is not { } cliente) return Erro.NaoEncontrado("Cliente");
        if (situacao.Anonimizado) return SemDados();
        await dados.RegistrarAsync(TipoRegistroPrivacidade.COPIA, c.ClienteId, usuario.Id, ct);
        return new CopiaDados(await dados.AvisoAsync(ct), relogio.Agora.UtcDateTime, cliente.Id, situacao.CriadoEm, cliente.Dados, cliente.Latitude, cliente.Longitude, await dados.PedidosAsync(c.ClienteId, ct));
    }

    public async Task<Resultado<TipoRegistroPrivacidade>> Handle(EliminarDados c, CancellationToken ct)
    {
        if (await dados.TravarClienteAsync(c.ClienteId, ct) is not { } situacao) return Erro.NaoEncontrado("Cliente");
        if (situacao.Anonimizado) return SemDados();
        if (situacao.Abertos > 0) return Erro.Regra("pedidos_abertos", $"Este cliente tem {situacao.Abertos} {(situacao.Abertos == 1 ? "pedido em andamento" : "pedidos em andamento")}. Entregue ou cancele antes de eliminar os dados.");

        var tipo = situacao.Pedidos == 0 ? TipoRegistroPrivacidade.EXCLUSAO : TipoRegistroPrivacidade.ANONIMIZACAO;
        await (tipo == TipoRegistroPrivacidade.EXCLUSAO ? dados.ExcluirClienteAsync(c.ClienteId, ct) : dados.AnonimizarClienteAsync(c.ClienteId, ct));
        await dados.RegistrarAsync(tipo, c.ClienteId, usuario.Id, ct);
        return tipo;
    }

    public async Task<Resultado<Nada>> Handle(AnonimizarUsuario c, CancellationToken ct)
    {
        if (!await dados.AnonimizarUsuarioAsync(c.Id, ct)) return Erro.Regra("usuario_em_uso", "Só é possível anonimizar um usuário inativo, e uma vez só.");
        await dados.RegistrarAsync(TipoRegistroPrivacidade.USUARIO, c.Id, usuario.Id, ct);
        return Nada.Valor;
    }

    private static Erro SemDados() => Erro.Conflito("cliente_anonimizado", "Os dados pessoais deste cliente já foram eliminados.");
}
