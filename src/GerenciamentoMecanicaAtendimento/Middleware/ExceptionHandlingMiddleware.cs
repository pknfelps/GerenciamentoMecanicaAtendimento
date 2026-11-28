using GerenciamentoMecanicaAtendimento.Domain.Exceptions;
using Microsoft.AspNetCore.Mvc;
using GerenciamentoMecanicaAtendimento.Application.Exceptions;
using System.Diagnostics;

namespace GerenciamentoMecanicaAtendimento.Middleware
{
    public class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        private RequestDelegate Next { get; } = next;
        private ILogger<ExceptionHandlingMiddleware> Logger { get; } = logger;

        public async Task InvokeAsync(HttpContext context)
        {
            var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "unmatched";
            var method = context.Request.Method is "GET" or "POST" or "PUT" or "PATCH" or "DELETE" or "HEAD" or "OPTIONS"
                ? context.Request.Method
                : "OTHER";
            var requestId = context.TraceIdentifier;
            var traceId = Activity.Current?.TraceId.ToString() ?? "unavailable";

            try
            {
                await Next(context);
            }
            catch (ApplicationBaseException exception)
            {
                Logger.LogWarning(
                    "Erro de aplicação tratado. StatusCode: {StatusCode}. ExceptionType: {ExceptionType}. RequestId: {RequestId}. TraceId: {TraceId}. HttpMethod: {HttpMethod}. Route: {Route}",
                    GetStatusCode(exception),
                    exception.GetType().FullName, requestId, traceId, method, route);

                await WriteProblemDetails(context, exception, GetStatusCode(exception));
            }
            catch (DomainBaseException exception)
            {
                Logger.LogWarning(
                    "Erro de domínio tratado. StatusCode: {StatusCode}. ExceptionType: {ExceptionType}. RequestId: {RequestId}. TraceId: {TraceId}. HttpMethod: {HttpMethod}. Route: {Route}",
                    GetStatusCode(exception),
                    exception.GetType().FullName, requestId, traceId, method, route);

                await WriteProblemDetails(context, exception, GetStatusCode(exception));
            }
            catch (OperationCanceledException exception) when (context.RequestAborted.IsCancellationRequested)
            {
                if (!context.Response.HasStarted)
                    context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;

                Logger.LogInformation(
                    "Requisição cancelada pelo cliente. StatusCode: {StatusCode}. ExceptionType: {ExceptionType}. RequestId: {RequestId}. TraceId: {TraceId}. HttpMethod: {HttpMethod}. Route: {Route}",
                    context.Response.StatusCode,
                    exception.GetType().FullName, requestId, traceId, method, route);
            }
            catch (Exception exception)
            {
                Logger.LogError(
                    "Erro inesperado durante a requisição. StatusCode: {StatusCode}. ExceptionType: {ExceptionType}. RequestId: {RequestId}. TraceId: {TraceId}. HttpMethod: {HttpMethod}. Route: {Route}",
                    StatusCodes.Status500InternalServerError,
                    exception.GetType().FullName, requestId, traceId, method, route);

                await WriteProblemDetails(
                    context,
                    exception,
                    StatusCodes.Status500InternalServerError,
                    "Erro interno do servidor",
                    "Ocorreu um erro inesperado ao processar a requisição.");
            }
        }

        private static int GetStatusCode(ApplicationBaseException exception) =>
            exception switch
            {
                InvalidRequestException => StatusCodes.Status400BadRequest,
                NotFoundException => StatusCodes.Status404NotFound,
                ConflictException => StatusCodes.Status409Conflict,
                ApplicationFailureException => StatusCodes.Status500InternalServerError,
                CustomerAccessSyncPendingException => StatusCodes.Status503ServiceUnavailable,
                _ => StatusCodes.Status500InternalServerError
            };

        private static int GetStatusCode(DomainBaseException exception) =>
            exception switch
            {
                DomainValidationException => StatusCodes.Status400BadRequest,
                _ => StatusCodes.Status500InternalServerError
            };

        private static async Task WriteProblemDetails(HttpContext context, Exception exception, int statusCode, string? title = null, string? detail = null)
        {
            if (context.Response.HasStarted)
                throw exception;

            context.Response.Clear();
            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/problem+json";

            var problemDetails = new ProblemDetails
            {
                Status = statusCode,
                Title = title ?? GetTitle(statusCode),
                Detail = detail ?? exception.Message,
                Instance = context.Request.Path
            };

            if (exception is CustomerAccessSyncPendingException pending)
            {
                problemDetails.Extensions["code"] = CustomerAccessSyncPendingException.Code;
                problemDetails.Extensions["customerId"] = pending.CustomerId;
                await context.Response.WriteAsJsonAsync(problemDetails, options: null,
                    contentType: "application/problem+json", cancellationToken: context.RequestAborted);
                return;
            }
            await context.Response.WriteAsJsonAsync(problemDetails, context.RequestAborted);
        }

        private static string GetTitle(int statusCode) =>
            statusCode switch
            {
                StatusCodes.Status400BadRequest => "Requisição inválida",
                StatusCodes.Status404NotFound => "Recurso não encontrado",
                StatusCodes.Status409Conflict => "Conflito",
                StatusCodes.Status503ServiceUnavailable => "Sincronização de acesso pendente",
                _ => "Erro interno do servidor"
            };
    }
}
