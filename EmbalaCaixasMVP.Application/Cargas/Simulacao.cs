using EmbalaCaixasMVP.Arrumacao;
using Microsoft.Extensions.Options;

namespace EmbalaCaixasMVP.Application.Cargas;

/// <summary>O módulo de arrumação direto: lista de veículos e lista de fardos entram, plano sai. Não usa cadastro nem grava nada.</summary>
public sealed record SimularCarga(IReadOnlyList<Veiculo> Veiculos, IReadOnlyList<Fardo> Fardos, ModoCarga Modo = ModoCarga.SOLTA, double ApoioMinimo = 0.75, Palete? Palete = null) : IQuery<Plano>;

public sealed class SimularCargaValidator : AbstractValidator<SimularCarga>
{
    public SimularCargaValidator()
    {
        RuleFor(c => c.Modo).IsInEnum();
        RuleFor(c => c.ApoioMinimo).InclusiveBetween(0.5, 1);
        RuleFor(c => c.Veiculos).NotEmpty().Must(v => v.Count <= 50).WithMessage("Envie no máximo 50 veículos.")
            .Must(v => v.Select(x => x.Id).Distinct().Count() == v.Count).WithMessage("Há veículos com o mesmo id.");
        RuleFor(c => c.Fardos).NotEmpty().Must(f => f.Sum(x => (long)x.Quantidade) <= 10_000).WithMessage("Envie no máximo 10.000 fardos.")
            .Must(f => f.Count <= 100 && f.Select(x => x.Id).Distinct().Count() == f.Count).WithMessage("Envie até 100 tipos de fardo, sem repetir o id.");
        RuleForEach(c => c.Veiculos).ChildRules(v =>
        {
            v.RuleFor(x => x.Interno.Comprimento).InclusiveBetween(500, 20000);
            v.RuleFor(x => x.Interno.Largura).InclusiveBetween(500, 3500);
            v.RuleFor(x => x.Interno.Altura).InclusiveBetween(500, 4000);
            v.RuleFor(x => x.CapacidadeKg).InclusiveBetween(100, 80000);
            v.RuleFor(x => x.Custo).GreaterThanOrEqualTo(0);
            v.RuleFor(x => x.Eixos).Must(e => e is null || (e.Traseiro > e.Dianteiro && e.TaraDianteiraKg >= 0 && e.TaraTraseiraKg >= 0 && e.LimiteDianteiroKg > e.TaraDianteiraKg && e.LimiteTraseiroKg > e.TaraTraseiraKg))
                .WithMessage("O eixo traseiro fica depois do dianteiro, e o limite de cada eixo é maior que a tara.");
        });
        RuleForEach(c => c.Fardos).ChildRules(f =>
        {
            f.RuleFor(x => x.Medidas.Comprimento).InclusiveBetween(50, 6000);
            f.RuleFor(x => x.Medidas.Largura).InclusiveBetween(50, 6000);
            f.RuleFor(x => x.Medidas.Altura).InclusiveBetween(10, 3000);
            f.RuleFor(x => x.PesoGramas).InclusiveBetween(100, 2_000_000);
            f.RuleFor(x => x.Quantidade).GreaterThanOrEqualTo(0);
            f.RuleFor(x => x.Entrega).InclusiveBetween(1, 100);
            f.RuleFor(x => x.EmpilhamentoMaximo).InclusiveBetween(1, 50);
        });
        RuleFor(c => c.Palete!).ChildRules(p =>
        {
            p.RuleFor(x => x.Comprimento).InclusiveBetween(400, 3000);
            p.RuleFor(x => x.Largura).InclusiveBetween(400, 3000);
            p.RuleFor(x => x.AlturaBase).InclusiveBetween(50, 400);
            p.RuleFor(x => x.AlturaMaxima).InclusiveBetween(500, 3200);
            p.RuleFor(x => x.PesoGramas).InclusiveBetween(1000, 200_000);
            p.RuleFor(x => x.CargaMaximaKg).InclusiveBetween(50, 5000);
        }).When(c => c.Palete is not null);
    }
}

public sealed class SimularCargaHandler(IOptions<ArrumacaoOpcoes> arrumacao) : IRequestHandler<SimularCarga, Resultado<Plano>>
{
    public Task<Resultado<Plano>> Handle(SimularCarga q, CancellationToken ct) => Task.FromResult<Resultado<Plano>>(
        Planejador.Planejar(q.Veiculos, q.Fardos, new() { Modo = q.Modo, ApoioMinimo = q.ApoioMinimo, Palete = q.Palete ?? new(), LimiteNucleos = arrumacao.Value.LimiteNucleos, TempoInsistencia = arrumacao.Value.Insistencia }, ct));
}
