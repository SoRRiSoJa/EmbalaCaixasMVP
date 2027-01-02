using System.Globalization;
using EmbalaCaixasMVP.Application.Cargas;
using EmbalaCaixasMVP.Application.Producao;
using EmbalaCaixasMVP.Application.Viagens;
using Microsoft.Extensions.DependencyInjection;

namespace EmbalaCaixasMVP.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        ValidatorOptions.Global.LanguageManager.Culture = new CultureInfo("pt-BR");
        services.AddMediatR(c =>
        {
            c.RegisterServicesFromAssembly(typeof(DependencyInjection).Assembly);
            c.AddOpenBehavior(typeof(ValidacaoBehavior<,>));
            c.AddOpenBehavior(typeof(TransacaoBehavior<,>));
        });
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);
        services.AddScoped<CargaServico>();
        services.AddScoped<FilaServico>();
        services.AddScoped<ProcessoServico>();
        services.AddScoped<MateriaisServico>();
        services.AddScoped<PlanoServico>();
        return services;
    }
}
