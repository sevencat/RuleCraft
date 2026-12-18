using System.IO.Compression;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace RuleCraft.Wms.Host;

/// <summary>
/// 内嵌规则设计器页面：挂在 <c>/rulecraft/designer</c> 下，<c>GET /rulecraft/designer</c>
/// （等价 <c>/rulecraft/designer/</c>）返回单文件 <c>index.html</c>
/// （前端由 web/ 工程构建：Vue 3 + Quasar + Vite + singlefile）。
/// <para>
/// 页面以<b>预压缩资源</b>形式内嵌在程序集里（<c>WebUI/index.html.gz</c>），
/// 部署时不需要随 exe 附带前端目录；客户端支持 gzip 时直接发压缩体，
/// 不支持时回退到解压后的明文（HTTP/1.0、curl、旧内核浏览器也能打开）。
/// </para>
/// 支持 <c>ETag</c> + <c>If-None-Match</c>，重复打开页面只回 304。
/// 不占用 <c>/</c>（留给宿主/测试台），也不会与 <c>/api/rule-engine/*</c> 冲突。
/// 实现方式参考 ZlmSharp 的 AdminPageEndpoints。
/// </summary>
public static class DesignerPageEndpoints
{
    /// <summary>页面路由前缀；路由层对尾部斜杠宽容，<c>/rulecraft/designer</c> 与 <c>/rulecraft/designer/</c> 都能命中。</summary>
    public const string DefaultRoutePrefix = "/rulecraft/designer";

    private const string FileName = "index.html";

    /// <summary>内嵌资源名（与 RuleCraft.Wms.Host.csproj 的 LogicalName 一致）。</summary>
    private const string GzipResource = "RuleCraft.Wms.Host.WebUI.index.html.gz";

    private const string ContentType = "text/html; charset=utf-8";

    public static void Map(IEndpointRouteBuilder endpoints, string routePrefix = DefaultRoutePrefix)
    {
        var prefix = routePrefix.TrimEnd('/');

        endpoints.MapGet(prefix, (RequestDelegate)ServeAsync);
        endpoints.MapGet(prefix + "/{file}", (RequestDelegate)(context =>
            string.Equals(context.Request.RouteValues["file"]?.ToString(), FileName, StringComparison.OrdinalIgnoreCase)
                ? ServeAsync(context)
                : NotFoundAsync(context, "not found")));
    }

    private static async Task ServeAsync(HttpContext context)
    {
        var assembly = typeof(DesignerPageEndpoints).Assembly;
        var accept = context.Request.Headers.AcceptEncoding.ToString();

        var (resourceName, encoding) = PickResource(assembly, accept);

        // 客户端不支持 gzip（curl、HTTP/1.0、旧内核浏览器）：回退到解压后的明文，
        // 不能直接 406，否则这些客户端完全打不开设计器页面。
        var etag = resourceName is null
            ? PlainEtag(assembly)
            : $"\"{encoding}-{ResourceLength(assembly, resourceName):x}-{assembly.ManifestModule.ModuleVersionId:N}\"";

        context.Response.Headers.CacheControl = "no-cache";
        context.Response.Headers.ETag = etag;

        if (IsNotModified(context, etag))
        {
            context.Response.StatusCode = StatusCodes.Status304NotModified;
            return;
        }

        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = ContentType;
        context.Response.Headers.Vary = "Accept-Encoding";

        if (resourceName is null)
        {
            var plain = PlainHtml.Value;
            if (plain is null)
            {
                await NotFoundAsync(
                        context,
                        "设计器页面资源缺失：请先在 web/ 目录执行 pnpm build"
                        + "（会把 index.html.gz 写回 samples/RuleCraft.Wms.Host/WebUI/）。")
                    .ConfigureAwait(false);
                return;
            }

            await context.Response.Body.WriteAsync(plain, context.RequestAborted).ConfigureAwait(false);
            return;
        }

        using var resource = assembly.GetManifestResourceStream(resourceName);
        if (resource is null)
        {
            await NotFoundAsync(
                    context,
                    $"设计器页面资源缺失：{resourceName}{Environment.NewLine}"
                    + "请先在 web/ 目录执行 pnpm build（会把 index.html.gz 写回 samples/RuleCraft.Wms.Host/WebUI/）。")
                .ConfigureAwait(false);
            return;
        }

        context.Response.Headers.ContentEncoding = encoding;
        await resource.CopyToAsync(context.Response.Body, context.RequestAborted).ConfigureAwait(false);
    }

    private static long ResourceLength(System.Reflection.Assembly assembly, string resourceName)
    {
        using var stream = assembly.GetManifestResourceStream(resourceName);
        return stream?.Length ?? 0;
    }

    private static string PlainEtag(System.Reflection.Assembly assembly) =>
        $"\"plain-{PlainHtml.Value?.Length ?? 0:x}-{assembly.ManifestModule.ModuleVersionId:N}\"";

    /// <summary>解压后的明文页面（只在客户端不支持 gzip 时用到），进程内缓存一次。</summary>
    private static readonly Lazy<byte[]?> PlainHtml = new(DecodeEmbedded, LazyThreadSafetyMode.ExecutionAndPublication);

    private static byte[]? DecodeEmbedded()
    {
        var assembly = typeof(DesignerPageEndpoints).Assembly;

        if (assembly.GetManifestResourceStream(GzipResource) is { } gz)
        {
            using (gz)
            using (var gunzip = new GZipStream(gz, CompressionMode.Decompress))
            using (var buffer = new MemoryStream())
            {
                gunzip.CopyTo(buffer);
                return buffer.ToArray();
            }
        }

        return null;
    }

    /// <summary>客户端接受 gzip 且资源存在时返回 gzip 资源；否则返回 (null, null) 走明文。</summary>
    private static (string? Resource, string? Encoding) PickResource(System.Reflection.Assembly assembly, string accept)
    {
        if (Accepts(accept, "gzip") && assembly.GetManifestResourceInfo(GzipResource) is not null)
        {
            return (GzipResource, "gzip");
        }

        return (null, null);
    }

    /// <summary>极简 Accept-Encoding 解析：只判断某个编码是否被接受（<c>q=0</c> 视为拒绝，<c>*</c> 视为接受非 br 的编码）。</summary>
    private static bool Accepts(string header, string coding)
    {
        var wildcard = false;

        foreach (var item in header.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = item.IndexOf(';');
            var name = separator < 0 ? item : item[..separator].Trim();
            var rejected = separator >= 0 && item[separator..].Contains("q=0", StringComparison.OrdinalIgnoreCase);

            if (string.Equals(name, coding, StringComparison.OrdinalIgnoreCase))
            {
                return !rejected;
            }

            if (name == "*" && !rejected)
            {
                wildcard = true;
            }
        }

        return wildcard;
    }

    private static bool IsNotModified(HttpContext context, string etag)
    {
        var header = context.Request.Headers.IfNoneMatch.ToString();
        if (header.Length == 0)
        {
            return false;
        }

        foreach (var item in header.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (item == "*" || string.Equals(item, etag, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static Task NotFoundAsync(HttpContext context, string message)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        context.Response.ContentType = "text/plain; charset=utf-8";
        return context.Response.WriteAsync(message);
    }
}
