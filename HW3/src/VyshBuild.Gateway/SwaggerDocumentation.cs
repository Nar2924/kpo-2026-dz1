using System.Text;
using Swashbuckle.AspNetCore.SwaggerUI;

namespace VyshBuild.Gateway;

internal static class SwaggerDocumentation
{
    public static void Configure(SwaggerUIOptions options)
    {
        options.SwaggerEndpoint("/openapi/v1.json", "ВышBuild API");
        options.HeadContent = Styles;

        using var template = new StreamReader(options.IndexStream());
        var index = template.ReadToEnd().Replace("</body>", ResponseCodes + "\n</body>", StringComparison.Ordinal);
        var indexBytes = Encoding.UTF8.GetBytes(index);
        options.IndexStream = () => new MemoryStream(indexBytes, writable: false);
    }

    private const string Styles = """
        <style>
            .swagger-ui .responses-wrapper:not(:has(.live-responses-table)),
            .swagger-ui .responses-wrapper > .opblock-section-header,
            .swagger-ui .responses-inner > .responses-table:not(.live-responses-table),
            .swagger-ui .responses-inner > div:has(.live-responses-table) > h4:last-child,
            .swagger-ui .opblock-post .opblock-section:not(:has(table.parameters)) > .opblock-section-header > .tab-header,
            .swagger-ui .opblock-post .parameters-container:not(:has(table.parameters)) {
                display: none;
            }

            #swagger-response-codes {
                padding-block: 1rem 2rem;
                border-top: 1px solid #80808066;
            }

            #swagger-response-codes .response-code-groups {
                display: grid;
                grid-template-columns: repeat(auto-fit, minmax(min(100%, 22rem), 1fr));
                gap: 1rem 2rem;
            }

            #swagger-response-codes li {
                margin-block: 0.4rem;
            }
        </style>
        """;

    private const string ResponseCodes = """
        <footer class="swagger-ui" aria-labelledby="swagger-response-codes-title">
            <div class="wrapper" id="swagger-response-codes">
                <h2 id="swagger-response-codes-title">Коды ответов API</h2>
                <div class="response-code-groups">
                    <section>
                        <h3>POST <code>/submissions</code></h3>
                        <ul>
                            <li><code>201</code> — сдача сохранена, в ответе отчёт со статусом <code>passed</code> или <code>failed</code>.</li>
                            <li><code>400</code> — поля запроса заполнены неверно или отсутствует файл.</li>
                            <li><code>413</code> — превышен допустимый размер файла или запроса.</li>
                            <li><code>502</code> — внутренний сервис вернул ошибку или некорректный ответ.</li>
                            <li><code>503</code> — внутренний сервис недоступен.</li>
                            <li><code>504</code> — внутренний сервис не ответил вовремя.</li>
                        </ul>
                    </section>
                    <section>
                        <h3>GET</h3>
                        <ul>
                            <li><code>200</code> — возвращён отчёт, список отчётов или сводка по заданию.</li>
                            <li><code>400</code> — некорректный идентификатор задания при запросе списка или сводки.</li>
                            <li><code>404</code> — отчёт по указанной сдаче не найден.</li>
                            <li><code>502</code> — внутренний сервис вернул ошибку или некорректный ответ.</li>
                            <li><code>503</code> — внутренний сервис недоступен.</li>
                            <li><code>504</code> — внутренний сервис не ответил вовремя.</li>
                        </ul>
                    </section>
                </div>
            </div>
        </footer>
        """;
}
