using EmbalaCaixasMVP.Application.Cadastros;
using EmbalaCaixasMVP.Application.Cargas;
using EmbalaCaixasMVP.Application.Estoque;
using EmbalaCaixasMVP.Application.Painel;
using EmbalaCaixasMVP.Application.Privacidade;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Application.Viagens;
using EmbalaCaixasMVP.Infrastructure.Rotas;
using EmbalaCaixasMVP.Application.Pedidos;
using EmbalaCaixasMVP.Application.Seguranca;
using EmbalaCaixasMVP.Infrastructure.Enderecos;
using EmbalaCaixasMVP.Infrastructure.Mensageria;
using EmbalaCaixasMVP.Infrastructure.Repositorios;
using EmbalaCaixasMVP.Infrastructure.Seguranca;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace EmbalaCaixasMVP.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuracao)
    {
        ConfiguracaoDapper.Iniciar();
        services.AddOptions<JwtOpcoes>().Bind(configuracao.GetSection(JwtOpcoes.Secao)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<EstabelecimentoOpcoes>().Bind(configuracao.GetSection(EstabelecimentoOpcoes.Secao)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<ArrumacaoOpcoes>().Bind(configuracao.GetSection(ArrumacaoOpcoes.Secao)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<SeedOpcoes>().Bind(configuracao.GetSection(SeedOpcoes.Secao));

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(sp =>
        {
            var conexao = new NpgsqlConnectionStringBuilder(sp.GetRequiredService<IConfiguration>().GetConnectionString("EmbalaCaixasMVP")
                ?? throw new InvalidOperationException("Defina ConnectionStrings__EmbalaCaixasMVP."))
            {
                Timezone = sp.GetRequiredService<IOptions<EstabelecimentoOpcoes>>().Value.FusoHorario
            };
            return new NpgsqlDataSourceBuilder(conexao.ConnectionString).UseLoggerFactory(sp.GetRequiredService<ILoggerFactory>()).Build();
        });

        services.AddScoped<SessaoDb>();
        services.AddScoped<IUnidadeDeTrabalho>(sp => sp.GetRequiredService<SessaoDb>());
        services.AddScoped<IOutbox, Outbox>();
        services.AddScoped<IIdempotencia, Idempotencia>();
        services.AddScoped<IUsuarioRepository, UsuarioRepository>();
        services.AddScoped<IParametrosRepository, ParametrosRepository>();
        services.AddScoped<IClienteRepository, ClienteRepository>();
        services.AddScoped<ICaixaRepository, CaixaRepository>();
        services.AddScoped<IVeiculoRepository, VeiculoRepository>();
        services.AddScoped<IMaquinaRepository, MaquinaRepository>();
        services.AddScoped<IProcessoRepository, ProcessoRepository>();
        services.AddScoped<IEstoqueRepository, EstoqueRepository>();
        services.AddScoped<IBloqueioRepository, BloqueioRepository>();
        services.AddScoped<IPapelRepository, PapelRepository>();
        services.AddScoped<IComposicaoRepository, ComposicaoRepository>();
        services.AddScoped<ITintaRepository, TintaRepository>();
        services.AddScoped<IFerramentaRepository, FerramentaRepository>();
        services.AddScoped<IAparaRepository, AparaRepository>();
        services.AddScoped<IEtiquetaRepository, EtiquetaRepository>();
        services.AddScoped<IAnaliseRepository, AnaliseRepository>();
        services.AddScoped<IContagemRepository, ContagemRepository>();
        services.AddScoped<IPedidoRepository, PedidoRepository>();
        services.AddScoped<ICargaRepository, CargaRepository>();
        services.AddScoped<IFilaRepository, FilaRepository>();
        services.AddScoped<IViagemRepository, ViagemRepository>();
        services.AddScoped<IPainelRepository, PainelRepository>();
        services.AddScoped<IPrivacidadeRepository, PrivacidadeRepository>();

        services.AddSingleton<IRelogio, Relogio>();
        services.AddSingleton<ISenhaServico, SenhaServico>();
        services.AddSingleton<ITokenServico, TokenServico>();
        services.AddConsultaCep(configuracao);
        services.AddRotas(configuracao);
        services.AddTransient<Migrador>();
        services.AddHostedService<ProcessadorOutbox>();
        return services;
    }
}
