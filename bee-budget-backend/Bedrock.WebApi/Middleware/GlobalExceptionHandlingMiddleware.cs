using Bedrock.WebApi.Responses;
using Bedrock.Infrastructure.Helpers;
using Microsoft.IdentityModel.Tokens;

namespace Bedrock.WebApi.Middleware
{
    /// <summary>
    /// 全局异常处理中间件，用于捕获并处理整个应用程序中的未处理异常。
    /// 通过统一处理所有未捕获的异常，确保API返回标准化的错误响应，提升用户体验和系统健壮性。
    /// </summary>
    public class GlobalExceptionHandlingMiddleware
    {
        private readonly ILogger<GlobalExceptionHandlingMiddleware> _logger;
        private readonly RequestDelegate _next;

        /// <summary>
        /// 构造函数注入下一个中间件委托。
        /// </summary>
        /// <param name="logger">日志记录器。</param>
        /// <param name="next">下一个中间件在管道中的委托。</param>
        public GlobalExceptionHandlingMiddleware(ILogger<GlobalExceptionHandlingMiddleware> logger, RequestDelegate next)
        {
            _logger = logger;
            _next = next;
        }

        /// <summary>
        /// 异常处理中间件的核心逻辑，负责处理每个HTTP请求。
        /// 在调用下一个中间件时捕获未处理的异常，并记录日志后返回适当的错误响应。
        /// </summary>
        /// <param name="context">当前HTTP上下文。</param>
        /// <returns>异步任务。</returns>
        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                // 调用下一个中间件
                await _next(context);
            }
            catch (Exception ex)
            {
                // 客户端主动断连（探活超时、浏览器取消）不算服务端故障：
                // 记 ERR 是噪音，写响应也没有意义（连接已断开）。
                if (ex is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
                {
                    return;
                }

                // 先分类再决定日志级别：业务可预期的 4xx 记 Information，
                // 只有未归类的异常才记 Error，避免错误日志里混入正常拒绝。
                var statusCode = StatusCodes.Status500InternalServerError;
                var apiResponse = ApiResponse<object>.Error(statusCode, "一个未处理的全局异常发生。");
                var level = LogLevel.Error;

                switch (ex)
                {
                    case ArgumentException argumentException:
                        statusCode = StatusCodes.Status400BadRequest;
                        apiResponse = ApiResponse<object>.BadRequest(argumentException.Message);
                        level = LogLevel.Information;
                        break;
                    case SecurityTokenException securityTokenException:
                        statusCode = StatusCodes.Status401Unauthorized;
                        apiResponse = ApiResponse<object>.Unauthorized(securityTokenException.Message);
                        level = LogLevel.Information;
                        break;
                    case UnauthorizedAccessException unauthorizedAccessException:
                        statusCode = StatusCodes.Status401Unauthorized;
                        apiResponse = ApiResponse<object>.Unauthorized(unauthorizedAccessException.Message);
                        level = LogLevel.Information;
                        break;
                    case KeyNotFoundException notFoundException:
                        statusCode = StatusCodes.Status404NotFound;
                        apiResponse = ApiResponse<object>.NotFound(notFoundException.Message);
                        level = LogLevel.Information;
                        break;
                    case InvalidOperationException invalidOperationException:
                        statusCode = StatusCodes.Status500InternalServerError;
                        apiResponse = ApiResponse<object>.Error(statusCode, invalidOperationException.Message);
                        break;
                    default:
                        break;
                }

                _logger.Log(level, ex, "请求处理异常：{Status} {Message}", statusCode, apiResponse.Message);

                context.Response.ContentType = "application/json";
                context.Response.StatusCode = statusCode;
                await context.Response.WriteAsJsonAsync(apiResponse);
            }
        }

    }

    /// <summary>
    /// 扩展方法，用于简化全局异常处理中间件的注册。
    /// </summary>
    public static class MiddlewareExtensions
    {
        /// <summary>
        /// 注册全局异常处理中间件的扩展方法。
        /// </summary>
        /// <param name="app">应用构建器。</param>
        /// <returns>配置后的应用构建器。</returns>
        public static IApplicationBuilder UseGlobalExceptionHandling(this IApplicationBuilder app)
        {
            return app.UseMiddleware<GlobalExceptionHandlingMiddleware>();
        }
    }
}