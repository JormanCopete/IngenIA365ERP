using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace IngenIA365ERP.API.IntegrationTests.Attachments;

/// <summary>
/// Un almacén compatible con S3 de verdad (MinIO) para probar lo que un <see cref="IAmazonS3"/> falso
/// no puede decir: que la política de un POST prefirmado ata tamaño, tipo, clave y huella; que un GET
/// prefirmado vence; y que borrar deja una marca mientras la versión sobrevive (feature 011, R17).
///
/// <para>
/// El bucket nace <b>versionado</b>, como el real: sin eso, la papelera de 90 días no existiría y las
/// pruebas de borrado pasarían por las razones equivocadas. Exige Docker Desktop encendido, como el
/// resto de las pruebas de integración.
/// </para>
/// </summary>
public sealed class MinioFixture : IAsyncLifetime
{
    public const string Bucket = "ingenia365-erp-attachments";

    /// <summary>
    /// La de Chainguard, no la que trae el paquete por defecto (<c>minio/minio</c>) ni la de quay.io: MinIO
    /// dejó de publicar en Docker Hub (el 2026-09-23 ya no bajaba, «repository does not exist») y desde
    /// octubre de 2026 <c>quay.io/minio/minio</c> responde 401. Su entrypoint es <c>/usr/bin/minio</c>, así
    /// que <c>server /data</c> sirve tal cual.
    /// </summary>
    public const string Imagen = "cgr.dev/chainguard/minio:latest";

    private const ushort Puerto = 9000;
    private const string Usuario = "minioadmin";
    private const string Clave = "minioadmin";

    // El contenedor genérico, no Testcontainers.Minio: ese paquete se quedó en la 4.15 y no carga con el núcleo que traen los demás.
    private readonly IContainer _minio = new ContainerBuilder(Imagen)
        .WithPortBinding(Puerto, true)
        .WithEnvironment("MINIO_ROOT_USER", Usuario)
        .WithEnvironment("MINIO_ROOT_PASSWORD", Clave)
        .WithCommand("server", "/data")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPath("/minio/health/ready").ForPort(Puerto)))
        .Build();

    /// <summary>Cliente administrativo del contenedor: puede listar versiones, a diferencia del ERP.</summary>
    public IAmazonS3 Cliente { get; private set; } = null!;

    /// <summary>La URL base del contenedor, para armar <c>AttachmentStorage:S3:ServiceUrl</c>.</summary>
    public string Endpoint => new UriBuilder(Uri.UriSchemeHttp, _minio.Hostname, _minio.GetMappedPublicPort(Puerto)).ToString();

    public async Task InitializeAsync()
    {
        await _minio.StartAsync();
        Cliente = CrearCliente();
        await Cliente.PutBucketAsync(new PutBucketRequest { BucketName = Bucket });
        await Cliente.PutBucketVersioningAsync(new PutBucketVersioningRequest
        {
            BucketName = Bucket,
            VersioningConfig = new S3BucketVersioningConfig { Status = VersionStatus.Enabled },
        });
    }

    /// <summary>Un cliente nuevo contra el contenedor, igual al que arma <c>S3BlobStore</c> con <c>ServiceUrl</c>.</summary>
    public IAmazonS3 CrearCliente() => new AmazonS3Client(
        new BasicAWSCredentials(Usuario, Clave),
        new AmazonS3Config { ServiceURL = Endpoint, ForcePathStyle = true, AuthenticationRegion = "us-east-1" });

    public async Task DisposeAsync()
    {
        Cliente?.Dispose();
        await _minio.DisposeAsync();
    }
}

/// <summary>Un solo contenedor para todas las pruebas que necesitan un almacén real.</summary>
[CollectionDefinition(Nombre)]
public sealed class ColeccionAlmacenMinio : ICollectionFixture<MinioFixture>
{
    public const string Nombre = "Almacén MinIO";
}
