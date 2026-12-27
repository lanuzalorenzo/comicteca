# 0001 — Por qué separé el código en capas y elegí SQLite

**Fecha:** 3 de noviembre de 2026
**Estado:** Aceptada (revisada el 27 de diciembre de 2026 tras la migración a Docker local)

## De qué iba

Una aplicación para mí solo, con una colección que cabe en un CSV y debe poder crecer hasta avisarme de las novedades. El modelo separa el Catálogo (colecciones, obras y fichas) de la cuenta (asociaciones con «Tengo» y «Leído»).

## Qué decidí

Separar el código en cuatro proyectos —dominio, aplicación, infraestructura y API— y guardar los datos con EF Core sobre SQLite, con el modelo escrito en C# y el esquema versionado con migraciones (Code First). Al arrancar se aplican las migraciones pendientes y, si la base está vacía, se carga el CSV configurado. SQLite vive en un volumen Docker local; no hay otro motor de persistencia en el código ni en el CI.

Pienso en ello como una cocina: la despensa guarda los ingredientes, la receta decide qué se hace con ellos y el cocinero ejecuta. Si meto la despensa dentro del cocinero, cada cambio me obliga a moverlo todo.

## Qué otras opciones tenía

| Opción | Lo bueno | Por qué no |
|---|---|---|
| Todo en un solo proyecto | Menos archivos y menos ceremonia | Quiero que se vea la arquitectura y separar la base facilita las pruebas por capa |
| Dapper y SQL escrito a mano | Control total de cada consulta | El modelo es pequeño y cambia; mantener el mapeo a mano cuesta más de lo que da |
| Un JSON sin base de datos | Cero infraestructura | La fase de novedades necesita escribir y consultar; acabaría rehaciendo lo que EF ya da |
| SQL Server u otro motor en la nube | Réplica gestionada y copias automáticas | La aplicación es de uso personal en la red de casa; el servidor añadía coste, credenciales y dependencia externa |

## Qué gano y qué pierdo

- **Gano** capas comprobables, pruebas contra una base real y una API que no monta los datos a mano. El dominio no depende del motor.
- **Pierdo** algo de comodidad frente a un motor cliente-servidor: SQLite no está pensado para varios escritores a la vez y las migraciones se generan para su proveedor. Para una cuenta y uso doméstico es suficiente.
- **Asumo** que, si el modelo cambia mucho, puedo reconstruir la base con las migraciones y una copia restaurable.
