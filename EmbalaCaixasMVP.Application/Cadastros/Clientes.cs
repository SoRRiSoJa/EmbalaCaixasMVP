using EmbalaCaixasMVP.Domain.Cadastros;

namespace EmbalaCaixasMVP.Application.Cadastros;

public sealed record EnderecoCep(string Cep, string? Logradouro, string? Bairro, string? Cidade, string? Uf, decimal? Latitude, decimal? Longitude);

public interface IConsultaCep
{
    /// <summary>Nulo quando o CEP não existe ou o serviço está fora do ar.</summary>
    Task<EnderecoCep?> BuscarAsync(string cep, CancellationToken ct);
}

public sealed record BuscarCep(string Cep) : IQuery<EnderecoCep>;

public sealed class BuscarCepHandler(IConsultaCep consulta) : IRequestHandler<BuscarCep, Resultado<EnderecoCep>>
{
    public async Task<Resultado<EnderecoCep>> Handle(BuscarCep q, CancellationToken ct)
    {
        if (Documento.SoDigitos(q.Cep) is not { Length: 8 } cep) return Erro.Regra("cep_invalido", "O CEP tem 8 números.");
        return await consulta.BuscarAsync(cep, ct) is { } e ? e : Erro.NaoEncontrado("CEP");
    }
}

public sealed record ClienteResumo
{
    public long Id { get; init; }
    public string Nome { get; init; } = "";
    public string? Documento { get; init; }
    public string? Telefone { get; init; }
    public string Cidade { get; init; } = "";
    public string Uf { get; init; } = "";
    public int Pedidos { get; init; }
    public bool Ativo { get; init; }
}

public sealed record ClienteDados
{
    public string Nome { get; init; } = "";
    public string? Documento { get; init; }
    public string? Contato { get; init; }
    public string? Telefone { get; init; }
    public string? Email { get; init; }
    public string? Cep { get; init; }
    public string? Logradouro { get; init; }
    public string? Numero { get; init; }
    public string? Complemento { get; init; }
    public string? Bairro { get; init; }
    public string Cidade { get; init; } = "";
    public string Uf { get; init; } = "";
    public string? Observacao { get; init; }
    /// <summary>Sem nada preenchido, recebe a qualquer hora.</summary>
    public Recebimento Recebimento { get; init; } = new();
    public bool Ativo { get; init; } = true;
}

public sealed record ClienteDto(long Id, ClienteDados Dados, decimal? Latitude, decimal? Longitude, decimal? DistanciaKm, bool Anonimizado = false);

public interface IClienteRepository
{
    Task<Pagina<ClienteResumo>> ListarAsync(string? busca, bool inativos, Paginacao pagina, CancellationToken ct);
    Task<ClienteDto?> ObterAsync(long id, CancellationToken ct);
    Task<bool> DocumentoEmUsoAsync(string documento, long? excetoId, CancellationToken ct);
    Task<long> InserirAsync(ClienteDados dados, decimal? latitude, decimal? longitude, CancellationToken ct);
    Task<bool> AtualizarAsync(long id, ClienteDados dados, decimal? latitude, decimal? longitude, CancellationToken ct);
}

public sealed record ListarClientes(string? Busca, bool Inativos, Paginacao Paginacao) : IQuery<Pagina<ClienteResumo>>;
public sealed record ObterCliente(long Id) : IQuery<ClienteDto>;
public sealed record SalvarCliente(long? Id, ClienteDados Dados) : ICommand<long>;

public sealed class SalvarClienteValidator : AbstractValidator<SalvarCliente>
{
    public static readonly string[] Estados = ["AC", "AL", "AM", "AP", "BA", "CE", "DF", "ES", "GO", "MA", "MG", "MS", "MT", "PA", "PB", "PE", "PI", "PR", "RJ", "RN", "RO", "RR", "RS", "SC", "SE", "SP", "TO"];

    public SalvarClienteValidator()
    {
        RuleFor(c => c.Dados.Nome).NotEmpty().MaximumLength(120).WithName("Nome");
        RuleFor(c => c.Dados.Documento).Must(Documento.Valido).WithMessage("O CPF ou CNPJ não confere.").When(c => !string.IsNullOrWhiteSpace(c.Dados.Documento));
        RuleFor(c => c.Dados.Telefone).Must(Telefones.Valido).WithMessage("Informe o telefone com DDD.").When(c => !string.IsNullOrWhiteSpace(c.Dados.Telefone));
        RuleFor(c => c.Dados.Email).EmailAddress().MaximumLength(120).When(c => !string.IsNullOrWhiteSpace(c.Dados.Email)).WithName("E-mail");
        RuleFor(c => c.Dados.Cep).Must(x => Documento.SoDigitos(x)?.Length == 8).WithMessage("O CEP tem 8 números.").When(c => !string.IsNullOrWhiteSpace(c.Dados.Cep));
        RuleFor(c => c.Dados.Cidade).NotEmpty().MaximumLength(80).WithName("Cidade");
        RuleFor(c => c.Dados.Uf).Must(u => Estados.Contains(u)).WithMessage("Escolha o estado.");
        RuleFor(c => c.Dados.Contato).MaximumLength(80).WithName("Contato");
        RuleFor(c => c.Dados.Logradouro).MaximumLength(120).WithName("Endereço");
        RuleFor(c => c.Dados.Numero).MaximumLength(15).WithName("Número");
        RuleFor(c => c.Dados.Complemento).MaximumLength(60).WithName("Complemento");
        RuleFor(c => c.Dados.Bairro).MaximumLength(80).WithName("Bairro");
        RuleFor(c => c.Dados.Observacao).MaximumLength(300).WithName("Observação");
        RuleFor(c => c.Dados.Recebimento).NotNull().WithName("Recebimento").Custom((r, v) => { if (r?.Problema() is { } problema) v.AddFailure(problema); });
    }
}

public sealed class ClientesHandler(IClienteRepository clientes, IConsultaCep ceps) :
    IRequestHandler<ListarClientes, Resultado<Pagina<ClienteResumo>>>, IRequestHandler<ObterCliente, Resultado<ClienteDto>>, IRequestHandler<SalvarCliente, Resultado<long>>
{
    public async Task<Resultado<Pagina<ClienteResumo>>> Handle(ListarClientes q, CancellationToken ct)
    {
        var pagina = await clientes.ListarAsync(q.Busca, q.Inativos, q.Paginacao, ct);
        // CPF inteiro só no cadastro. CNPJ é de empresa e aparece completo.
        return pagina with { Itens = [.. pagina.Itens.Select(c => c with { Documento = Documento.Ocultar(c.Documento) })] };
    }

    public async Task<Resultado<ClienteDto>> Handle(ObterCliente q, CancellationToken ct) => await clientes.ObterAsync(q.Id, ct) is { } c ? c : Erro.NaoEncontrado("Cliente");

    public async Task<Resultado<long>> Handle(SalvarCliente c, CancellationToken ct)
    {
        var dados = c.Dados with { Documento = Documento.Normalizar(c.Dados.Documento), Telefone = Documento.SoDigitos(c.Dados.Telefone), Cep = Documento.SoDigitos(c.Dados.Cep) };
        if (dados.Documento is { } doc && await clientes.DocumentoEmUsoAsync(doc, c.Id, ct)) return Erro.Conflito("documento_em_uso", "Já existe um cliente com este CPF ou CNPJ.");

        var atual = c.Id is { } id ? await clientes.ObterAsync(id, ct) : null;
        if (c.Id is not null && atual is null) return Erro.NaoEncontrado("Cliente");
        if (atual is { Anonimizado: true }) return Erro.Conflito("cliente_anonimizado", "Os dados pessoais deste cliente foram eliminados. Se voltar a comprar, faça um cadastro novo.");

        // A localização vem do CEP e só é buscada de novo quando ele muda ou ainda falta.
        var (latitude, longitude) = (atual?.Latitude, atual?.Longitude);
        if (dados.Cep is null) (latitude, longitude) = (null, null);
        else if (dados.Cep != atual?.Dados.Cep || latitude is null)
        {
            var endereco = await ceps.BuscarAsync(dados.Cep, ct);
            (latitude, longitude) = (endereco?.Latitude, endereco?.Longitude);
        }
        if (c.Id is null) return await clientes.InserirAsync(dados, latitude, longitude, ct);
        await clientes.AtualizarAsync(c.Id.Value, dados, latitude, longitude, ct);
        return c.Id.Value;
    }
}
