using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.IdentityModel.Tokens;
using Bedrock.Infrastructure.Helpers;
using Bedrock.WebApi.Responses;

namespace Bedrock.WebApi.Filters
{
    /// <summary>
    /// 自定义API异常过滤器，用于全局处理API请求中的异常。
    /// 通过捕获未处理的异常并返回标准化的错误响应，提升API的健壮性和用户体验。
    /// </summary>
    public class ApiExceptionFilter : IExceptionFilter
    {
        private readonly ILogger<ApiExceptionFilter> _logger;

        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="logger"></param>
        /// <exception cref="ArgumentNullException"></exception>
        public ApiExceptionFilter(ILogger<ApiExceptionFilter> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// 当发生未处理的异常时调用此方法。
        /// 捕获异常、生成标准化错误响应，并记录详细日志。
        /// </summary>
        /// <param name="context">提供有关当前HTTP请求和响应的信息。</param>
        public void OnException(ExceptionContext context)
        {
            // 初始化错误响应对象；默认按服务端故障记 Error
            ApiResponse<object> errorResponse;
            var level = LogLevel.Error;

            // 根据不同的异常类型生成相应的错误响应，并决定日志级别：
            // 4xx 是业务可预期的拒绝（输错密码、令牌过期等），记 Information；
            // 500 和未归类的异常才是真故障，记 Error。
            // 与 GlobalExceptionHandlingMiddleware 的分级策略保持一致。
            switch (context.Exception)
            {
                case ArgumentException argumentException:
                    // 参数异常，通常由于无效输入引起
                    errorResponse = ApiResponse<object>.BadRequest(argumentException.Message);
                    level = LogLevel.Information;
                    break;
                case SecurityTokenException securityTokenException:
                    // 安全令牌异常，可能由于无效或过期的JWT引起
                    errorResponse = ApiResponse<object>.Unauthorized(securityTokenException.Message);
                    level = LogLevel.Information;
                    break;
                case UnauthorizedAccessException unauthorizedAccessException:
                    // 未经授权访问异常，表示用户没有访问权限
                    errorResponse = ApiResponse<object>.Unauthorized(unauthorizedAccessException.Message);
                    level = LogLevel.Information;
                    break;
                case KeyNotFoundException keyNotFoundException:
                    // 键未找到异常，通常表示资源不存在
                    errorResponse = ApiResponse<object>.NotFound(keyNotFoundException.Message);
                    level = LogLevel.Information;
                    break;
                case InvalidOperationException invalidOperationException:
                    // 操作无效异常，通常表示服务器遇到了未曾预料的状态
                    errorResponse = ApiResponse<object>.Error(500, invalidOperationException.Message);
                    break;
                default:
                    // 默认情况下处理所有其他类型的异常
                    // 返回500内部服务器错误
                    errorResponse = ApiResponse<object>.Error(500, "一个未处理的API请求异常发生。");
                    break;
            }

            _logger.Log(level, context.Exception, "请求处理异常 (Path: {Path}, Status: {Status})：{Message}",
                context.HttpContext.Request.Path, errorResponse.Code, errorResponse.Message);

            // 设置ActionResult为包含错误信息的对象结果，并指定状态码
            context.Result = new ObjectResult(errorResponse)
            {
                StatusCode = errorResponse.Code
            };

            // 标记异常已处理，防止MVC框架进一步处理该异常
            context.ExceptionHandled = true;
        }
    }
}