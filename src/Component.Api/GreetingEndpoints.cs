using Component.Core;

using Microsoft.AspNetCore.Http.HttpResults;

namespace Component.Api;

internal static class GreetingEndpoints
{
    public static IEndpointRouteBuilder MapGreetingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/greetings/{name}", Greet).WithName(nameof(Greet));

        return endpoints;
    }

    private static Results<Ok<GreetingResponse>, ValidationProblem> Greet(string name, IGreetingService greetings)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { [nameof(name)] = ["Name must not be blank."] });
        }

        return TypedResults.Ok(new GreetingResponse(greetings.Greet(name)));
    }
}

internal sealed record GreetingResponse(string Message);
