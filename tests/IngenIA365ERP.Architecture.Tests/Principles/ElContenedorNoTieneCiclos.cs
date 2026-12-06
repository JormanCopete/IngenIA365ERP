using System.Reflection;
using IngenIA365ERP.Application;
using Microsoft.Extensions.DependencyInjection;

namespace IngenIA365ERP.Architecture.Tests.Principles;

/// <summary>
/// Ningún servicio de Application se pide a sí mismo, directa o indirectamente (2026-12-05). El contenedor detecta un ciclo entre constructores y lanza
/// «circular dependency», pero <b>no</b> el que pasa por una fábrica (<c>sp =&gt; sp.GetRequiredService&lt;X&gt;()</c>): ése se resuelve en recursión hasta que
/// <c>StackGuard</c> la pasa a otro hilo, y ese hilo espera para siempre el cerrojo del ámbito que tiene el primero. La petición queda colgada sin un error y
/// sin tocar la base. Así entró la feature 035: la fuente de aprobación de las notas de ajuste pedía en su constructor a Recaudo, cuyo grafo vuelve, por
/// <c>IContratoDeCuentas</c>, al motor que recibe todas las fuentes; la primera solicitud de crédito y el primer borrador de venta se colgaban.
/// <para>
/// La prueba arma el grafo de lo que registra <see cref="DependencyInjection.AddApplicationServices"/>: por cada registro, lo que pide su constructor más largo
/// (como el contenedor) o, si es una fábrica, lo que la fábrica pide al correrla contra un proveedor que sólo anota y devuelve vacío. Un parámetro
/// <c>IEnumerable&lt;T&gt;</c> va a todos los registros de <c>T</c>; uno simple, al último. Lo que se pide por <see cref="IServiceProvider"/> al usarlo no es
/// arista: es la forma de romper un ciclo. Lo que registra otra capa (Persistence, la API) y los genéricos abiertos quedan fuera.
/// </para>
/// </summary>
public class ElContenedorNoTieneCiclos
{
    [Fact]
    public void Los_servicios_de_la_aplicacion_no_se_piden_en_circulo()
    {
        var registros = new ServiceCollection();
        registros.AddApplicationServices();

        var ciclos = GrafoDeServicios.De(registros).Ciclos();

        Assert.True(ciclos.Count == 0,
            "Hay servicios que se piden en círculo; el contenedor no lo detecta si el ciclo pasa por una fábrica y la primera resolución se cuelga. "
            + "Resuelva uno de los eslabones al usarlo (IServiceProvider), como EmisionFiscalDeLaConfirmacion o FuenteDeAprobacionDeAjustes:\n"
            + string.Join("\n", ciclos));
    }

    [Fact]
    public void La_prueba_ve_un_ciclo_que_pasa_por_una_fabrica()
    {
        var registros = new ServiceCollection();
        registros.AddScoped<IUno>(sp => sp.GetRequiredService<Uno>());
        registros.AddScoped<Uno>();
        registros.AddScoped<IFuente, FuenteQuePideUno>();
        registros.AddScoped<IFuente, OtraFuente>();
        registros.AddScoped<Motor>();

        var ciclos = GrafoDeServicios.De(registros).Ciclos();

        Assert.Single(ciclos);
        Assert.Contains(nameof(FuenteQuePideUno), ciclos[0]);
        Assert.Contains("fábrica", ciclos[0]);
    }

    private interface IUno { }

    private interface IFuente { }

    private sealed class Uno(Motor motor) : IUno
    {
        public Motor Motor { get; } = motor;
    }

    private sealed class Motor(IEnumerable<IFuente> fuentes)
    {
        public IEnumerable<IFuente> Fuentes { get; } = fuentes;
    }

    private sealed class FuenteQuePideUno(IUno uno) : IFuente
    {
        public IUno Uno { get; } = uno;
    }

    private sealed class OtraFuente(IServiceProvider servicios) : IFuente
    {
        public IServiceProvider Servicios { get; } = servicios;
    }

    /// <summary>El grafo de los registros: un nodo por registro y una arista por cada servicio que pide.</summary>
    private sealed class GrafoDeServicios
    {
        private readonly List<ServiceDescriptor> _nodos;
        private readonly List<int>[] _aristas;

        private GrafoDeServicios(List<ServiceDescriptor> nodos)
        {
            _nodos = nodos;
            var porTipo = nodos.Select((d, i) => (d.ServiceType, i)).ToLookup(x => x.ServiceType, x => x.i);
            _aristas = nodos.Select(d => Pedidos(d).SelectMany(t => Destinos(t, porTipo)).Distinct().ToList()).ToArray();
        }

        public static GrafoDeServicios De(IServiceCollection registros) =>
            new(registros.Where(d => !d.IsKeyedService && !d.ServiceType.IsGenericTypeDefinition).ToList());

        private static IEnumerable<int> Destinos(Type pedido, ILookup<Type, int> porTipo)
        {
            if (pedido.IsGenericType && pedido.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                return porTipo[pedido.GetGenericArguments()[0]];
            var todos = porTipo[pedido];
            return todos.Any() ? [todos.Last()] : [];
        }

        private static IEnumerable<Type> Pedidos(ServiceDescriptor d)
        {
            if (d.ImplementationType is { } tipo)
            {
                var constructor = tipo.GetConstructors(BindingFlags.Public | BindingFlags.Instance).OrderByDescending(c => c.GetParameters().Length).FirstOrDefault();
                return constructor?.GetParameters().Select(p => p.ParameterType) ?? [];
            }
            if (d.ImplementationFactory is { } fabrica)
            {
                var grabadora = new Grabadora();
                try { fabrica(grabadora); }
                catch (Exception) { /* Con vacíos la fábrica puede fallar después de pedir: lo pedido hasta ahí ya quedó anotado. */ }
                return grabadora.Pedidos;
            }
            return [];
        }

        private string Nombre(int i)
        {
            var d = _nodos[i];
            var de = d.ImplementationType is { } t ? t.Name : d.ImplementationFactory is not null ? "fábrica" : "instancia";
            return d.ServiceType.Name == de ? de : $"{d.ServiceType.Name} ({de})";
        }

        /// <summary>Un ciclo por cada componente fuertemente conexo (Tarjan), escrito como el camino que vuelve a su primer nodo.</summary>
        public List<string> Ciclos()
        {
            var indice = new int[_nodos.Count];
            var bajo = new int[_nodos.Count];
            var enPila = new bool[_nodos.Count];
            Array.Fill(indice, -1);
            var pila = new Stack<int>();
            var siguiente = 0;
            var ciclos = new List<string>();

            void Visitar(int v)
            {
                indice[v] = bajo[v] = siguiente++;
                pila.Push(v);
                enPila[v] = true;
                foreach (var w in _aristas[v])
                {
                    if (indice[w] < 0) { Visitar(w); bajo[v] = Math.Min(bajo[v], bajo[w]); }
                    else if (enPila[w]) bajo[v] = Math.Min(bajo[v], indice[w]);
                }
                if (bajo[v] != indice[v]) return;
                var componente = new HashSet<int>();
                int x;
                do { x = pila.Pop(); enPila[x] = false; componente.Add(x); } while (x != v);
                if (componente.Count > 1 || _aristas[v].Contains(v))
                    ciclos.Add(Camino(v, componente));
            }

            for (var v = 0; v < _nodos.Count; v++)
                if (indice[v] < 0) Visitar(v);
            return ciclos;
        }

        private string Camino(int inicio, HashSet<int> componente)
        {
            var previo = new Dictionary<int, int>();
            var cola = new Queue<int>([inicio]);
            var cierre = -1;
            while (cola.Count > 0 && cierre < 0)
            {
                var v = cola.Dequeue();
                foreach (var w in _aristas[v].Where(componente.Contains))
                {
                    if (w == inicio) { cierre = v; break; }
                    if (previo.TryAdd(w, v)) cola.Enqueue(w);
                }
            }
            var camino = new List<int> { inicio };
            for (var v = cierre; v != inicio && v >= 0; v = previo[v]) camino.Insert(1, v);
            camino.Add(inicio);
            return "  " + string.Join(" → ", camino.Select(Nombre));
        }
    }

    /// <summary>El proveedor con que corre cada fábrica: anota lo que pide y devuelve vacío (null, o una colección vacía).</summary>
    private sealed class Grabadora : IServiceProvider, ISupportRequiredService
    {
        public List<Type> Pedidos { get; } = [];

        public object? GetService(Type serviceType)
        {
            Pedidos.Add(serviceType);
            return Vacio(serviceType);
        }

        public object GetRequiredService(Type serviceType) => GetService(serviceType)!;

        private static object? Vacio(Type tipo) =>
            tipo.IsGenericType && tipo.GetGenericTypeDefinition() == typeof(IEnumerable<>) ? Array.CreateInstance(tipo.GetGenericArguments()[0], 0)
            : tipo.IsValueType ? Activator.CreateInstance(tipo)
            : null;
    }
}
