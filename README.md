# Clínica Dental — API

[![CI](https://github.com/Diegoalru/clinica-dental-api-cloud/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Diegoalru/clinica-dental-api-cloud/actions/workflows/ci.yml)
[![Despliegue](https://github.com/Diegoalru/clinica-dental-api-cloud/actions/workflows/deploy.yml/badge.svg?branch=main)](https://github.com/Diegoalru/clinica-dental-api-cloud/actions/workflows/deploy.yml)

API REST del **sistema web para consultorios dentales**: pacientes, odontólogos, servicios, horarios, citas, expediente clínico y reportes, con permisos distintos para cada rol.

Reemplaza los calendarios compartidos y las hojas de cálculo por una sola fuente de información. Antes de guardar una cita revisa el horario del odontólogo, sus bloqueos y las demás citas, y cada cambio de estado queda en una bitácora.

**Contenido:** [En producción](#en-producción) · [Proyecto](#proyecto) · [Stack](#stack-tecnológico) · [Arquitectura](#arquitectura-y-decisiones-clave) · [Instalación local](#instalación-local) · [Pruebas](#pruebas-y-calidad) · [Despliegue](#despliegue-en-la-nube) · [Credenciales](#credenciales-de-prueba) · [API](#documentación-de-la-api) · [Estructura](#estructura) · [Problemas comunes](#problemas-comunes)

## En producción

| Recurso | Enlace |
|---|---|
| Aplicación web | <https://purple-pebble-0511f9e10.6.azurestaticapps.net> |
| API (no tiene página de inicio: use la documentación) | <https://ca-clinica-dental-api.delightfulplant-17665feb.eastus.azurecontainerapps.io> |
| Documentación interactiva (Scalar) | <https://ca-clinica-dental-api.delightfulplant-17665feb.eastus.azurecontainerapps.io/api/scalar/v1> |
| Documento OpenAPI | <https://ca-clinica-dental-api.delightfulplant-17665feb.eastus.azurecontainerapps.io/api/openapi/v1.json> |
| Estado del API | <https://ca-clinica-dental-api.delightfulplant-17665feb.eastus.azurecontainerapps.io/api/v1/health> |

El API escala a cero cuando nadie lo usa: la primera solicitud después de un rato puede tardar unos segundos.

## Proyecto

Proyecto final del curso **Desarrollo de Aplicaciones para la Computación en la Nube (16-0550)**, ULACIT, III Cuatrimestre 2026, **Grupo 2**. Profesora: Karol Leal.

| Integrante | Rol principal |
|---|---|
| David Ureña Aguilar | Coordinación y producto |
| Daniel Cordero Calderón | Backend y seguridad |
| Axel Esteban Umaña Marín | Frontend y experiencia |
| Andrés Váquez Chavarría | Datos y calidad |
| Diego Rubí Salas | Automatización de despliegues (CI/CD) |

El sistema está dividido en tres repositorios:

| Repositorio | Contenido |
|---|---|
| [clinica-dental-cloud](https://github.com/durena-dev/clinica-dental-cloud) | Base de datos: migraciones, datos de prueba, DER y diagramas de flujo |
| **clinica-dental-api-cloud** (este) | API REST en .NET |
| [clinica-dental-web-cloud](https://github.com/Diegoalru/clinica-dental-web-cloud) | Frontend en React |

## Stack tecnológico

| Capa | Tecnología y versión |
|---|---|
| Plataforma | .NET 10, ASP.NET Core Web API |
| Acceso a datos | Entity Framework Core 10.0.14, Npgsql.EntityFrameworkCore.PostgreSQL 10.0.3 |
| Seguridad | JWT (Microsoft.AspNetCore.Authentication.JwtBearer 10.0.14), BCrypt.Net-Next 4.2.0 |
| Documentación | OpenAPI (Microsoft.AspNetCore.OpenApi 10.0.14), Scalar.AspNetCore 2.18.7 |
| Base de datos | PostgreSQL 17 con la extensión `btree_gist` |
| Pruebas | xUnit 2.9.3 |
| Contenedor | `dotnet/aspnet:10.0-noble-chiseled`, unos 136 MB (el límite del curso es 200 MB) |

**Servicios en la nube:**

| Servicio | Uso |
|---|---|
| Azure Container Apps (`eastus`) | Ejecuta el API, de 0 a 1 réplica |
| Azure Static Web Apps, plan Free (`centralus`) | Publica el frontend |
| Supabase (East US) | PostgreSQL administrado, por el *transaction pooler* (puerto 6543) |
| GitHub Container Registry (GHCR) | Guarda la imagen Docker de cada versión |
| GitHub Actions | Integración continua y despliegue |

## Arquitectura y decisiones clave

```mermaid
flowchart LR
    U["Usuarios<br/>navegador web o móvil"] -->|HTTPS| W["Frontend React<br/>Azure Static Web Apps"]
    W -->|"JSON + JWT"| A["API .NET 10<br/>Azure Container Apps"]
    A -->|"SQL, transaction pooler"| D[("PostgreSQL 17<br/>Supabase")]
    G["GitHub Actions"] -->|imagen Docker| R["GHCR"]
    R --> A
    G -->|"despliegue con OIDC"| A
    G -->|"publica dist"| W
```

El API es una sola aplicación modular, no microservicios. Cada solicitud pasa por un controlador (ruta, rol y validación), un servicio (reglas de negocio y transacciones) y EF Core.

| Decisión | Por qué |
|---|---|
| **Twelve-Factor** | La configuración llega por variables de entorno, los logs salen en JSON por la salida estándar y el API no guarda sesión: cualquier instancia atiende cualquier solicitud. |
| **Primero la base (*database-first*)** | El esquema vive en las migraciones de `clinica-dental-cloud`. El modelo de EF Core se genera desde la base con un *scaffold*; el API no crea ni modifica tablas. |
| **Hora de Costa Rica** | La base guarda UTC. Una fecha sin zona se toma como hora de Costa Rica, y las respuestas salen con `-06:00`. Así el resultado no depende de la zona del servidor. |
| **Sin citas traslapadas** | La disponibilidad se valida dentro de una transacción. Si dos personas reservan a la vez, una restricción de exclusión de PostgreSQL (`btree_gist`) rechaza la segunda y el API responde 409. |
| **Permisos por rol y por dueño** | Además del rol, el API limita los datos: un paciente ve solo sus citas, y un odontólogo, solo las suyas y los expedientes de sus pacientes. |
| **RLS sin políticas** | Las tablas tienen *Row Level Security* activado y ninguna política, así que la API pública de Supabase no puede leer nada. Solo entra este API. |
| **Expediente y cita, juntos** | Guardar el expediente, completar la cita y escribir la bitácora ocurre en una sola transacción: o se guarda todo, o nada. |
| **OIDC sin contraseñas** | GitHub Actions entra a Azure con una credencial federada de corta duración. No hay contraseñas de Azure guardadas en GitHub. |
| **Imagen *chiseled*** | Sin shell ni gestor de paquetes y con usuario sin privilegios: menos tamaño y menos superficie de ataque. El CI falla si la imagen llega a 200 MB. |
| **Errores uniformes** | Todos los errores usan ProblemDetails (RFC 9457), con el mensaje en español en `title`. |

## Instalación local

### Requisitos

- [.NET SDK 10](https://dotnet.microsoft.com/download)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/)
- Una base de datos con el esquema y los datos de prueba. Para crearla en local con la Supabase CLI, siga el README de [clinica-dental-cloud](https://github.com/durena-dev/clinica-dental-cloud#levantar-la-base-de-datos-local): queda en el puerto 54322.

Los comandos son de PowerShell.

### Opción 1: con .NET

1. Clone el repositorio y copie la plantilla de configuración. El archivo copiado no se sube a Git.

   ```powershell
   git clone https://github.com/Diegoalru/clinica-dental-api-cloud.git
   cd clinica-dental-api-cloud
   Copy-Item clinica-dental-api-cloud/appsettings.example.json clinica-dental-api-cloud/appsettings.Development.json
   ```

2. Genere una clave y péguela en `Jwt:Key`, dentro de `appsettings.Development.json`:

   ```powershell
   $bytes = New-Object byte[] 48
   [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
   [Convert]::ToBase64String($bytes)
   ```

3. Inicie el API:

   ```powershell
   dotnet run --project clinica-dental-api-cloud --launch-profile http
   ```

El API queda en `http://localhost:5125` y la documentación, en <http://localhost:5125/api/scalar/v1>.

### Opción 2: con Docker

```powershell
docker build -t clinica-dental-api -f clinica-dental-api-cloud/Dockerfile .

docker run -d --name clinica-api -p 5125:8080 `
  -e ConnectionStrings__ClinicaDental="Host=host.docker.internal;Port=54322;Database=postgres;Username=postgres;Password=postgres;GSS Encryption Mode=Disable" `
  -e Jwt__Key="<clave aleatoria de al menos 32 bytes>" `
  -e Cors__AllowedOrigins__0="http://localhost:5173" `
  clinica-dental-api
```

### Opción 3: sistema completo con Docker Compose

El equipo usa un `docker-compose.yml` que levanta la base, el API y el frontend. Está en la carpeta que contiene los tres repositorios, no dentro de este:

```powershell
Copy-Item .env.example .env     # y defina JWT_KEY
docker compose up --build -d
```

La web queda en `http://localhost:3000`, y el API, en `http://localhost:5125`.

### Variables de entorno

La referencia completa está en [`.env.example`](.env.example). El API no arranca si falta un valor obligatorio.

| Variable | Obligatoria | Descripción |
|---|---|---|
| `ConnectionStrings__ClinicaDental` | Sí | Cadena de conexión a PostgreSQL |
| `Jwt__Key` | Sí | Clave aleatoria para firmar los tokens, de al menos 32 bytes |
| `Cors__AllowedOrigins__0` | Para usar el frontend | Origen autorizado; agregue `__1`, `__2`… para más |
| `Jwt__ExpiresInMinutes` | No | Duración del token en minutos; 120 por defecto |
| `Jwt__Issuer`, `Jwt__Audience` | No | Emisor y audiencia; ya tienen valor por defecto |

Para conectarse a Supabase se usa el **transaction pooler**, porque la conexión directa solo funciona por IPv6 y falla desde Docker y Azure:

```
Host=aws-0-us-east-1.pooler.supabase.com;Port=6543;Database=postgres;Username=postgres.<project-ref>;Password=<contraseña>;SSL Mode=Require;Trust Server Certificate=true;No Reset On Close=true;GSS Encryption Mode=Disable
```

La contraseña la comparte el equipo por un canal privado. Nunca se sube al repositorio.

## Pruebas y calidad

```powershell
dotnet test                           # 348 pruebas unitarias (xUnit)
dotnet format --verify-no-changes     # formato del código
```

Las pruebas no necesitan base de datos. Cubren las reglas de las citas, la disponibilidad, las fechas en hora de Costa Rica, la validación de las solicitudes, los reportes y qué rol puede usar cada endpoint.

| Workflow | Cuándo corre | Qué hace |
|---|---|---|
| [`ci.yml`](.github/workflows/ci.yml) | PR y push a `dev` o `main` | Formato, compilación, pruebas, imagen Docker y límite de 200 MB |
| [`deploy.yml`](.github/workflows/deploy.yml) | Push a `main` o a mano | Publica la imagen en GHCR, actualiza Azure y comprueba que el API responda |
| [`enforce-dev-to-main.yml`](.github/workflows/enforce-dev-to-main.yml) | PR hacia `main` | Solo acepta cambios que vengan de `dev` |

**Flujo de trabajo:** las ramas (`feature/…`, `fix/…`, `docs/…`, `chore/…`) salen de `dev` y vuelven por pull request. `main` está protegida: exige una aprobación y el CI en verde. Los commits siguen [Conventional Commits](https://www.conventionalcommits.org/es/).

## Despliegue en la nube

Cada push a `main` publica una versión nueva sin pasos manuales:

1. Se construye la imagen Docker y se sube a GHCR con el SHA del commit como etiqueta.
2. GitHub Actions entra a Azure con OIDC y actualiza la Container App a esa imagen.
3. El workflow llama a `/api/v1/health` y falla si el API no responde.

Para replicar el despliegue desde cero, la guía [`infra/azure/README.md`](infra/azure/README.md) explica cómo crear los recursos, la credencial de GitHub y las variables.

Cuando cambia el esquema, el orden es: primero la migración en Supabase, después el API y al final el frontend.

## Correos de las citas

El paciente recibe un correo cuando su cita se agenda, se reprograma o se cancela, y un recordatorio 24 horas antes.
Los flujos de citas guardan cada aviso en la tabla `notifications`, en la misma transacción que la cita, y el
despachador (`NotificationDispatcher`) los envía por SMTP con MailKit:

- **Dentro del API** (`Notifications__Enabled=true`): un worker envía en segundos lo que acaba de guardarse, y revisa
  cada minuto lo que venció.
- **Job programado:** `dotnet clinica-dental-api-cloud.dll --dispatch-notifications` (o `dotnet run --project
  clinica-dental-api-cloud -- --dispatch-notifications`) no levanta el servidor web: envía lo vencido y termina. En
  Azure corre cada 5 minutos, para que los recordatorios salgan aunque el API esté apagado por falta de tráfico
  ([infra/azure/README.md](infra/azure/README.md)). Sale con código 1 si no pudo enviar (credenciales, servidor,
  límite diario de Gmail).

Los dos pueden correr a la vez: cada fila se bloquea con `SKIP LOCKED`, así que nunca se envía dos veces en la
operación normal.

| Situación | Qué pasa con la fila |
|---|---|
| El servidor aceptó el correo | `SENT`, con `sent_at` |
| Fallo transitorio (servidor ocupado, conexión caída, timeout) | Sigue `PENDING`: `retry_count` + 1 y `scheduled_for` pasa al próximo intento (1, 5 y 15 minutos). Después del tercer reintento, `FAILED` |
| Destinatario o mensaje rechazado, paciente sin correo, correo inválido o de un dominio de prueba (`.example`) | `FAILED`, con el motivo en `last_error` |
| La cita se canceló, se reprogramó o ya empezó | `CANCELLED` |
| Credenciales o servidor SMTP mal configurados | La fila no cambia; se registra el error y se reintenta en la siguiente pasada |

Notas:

- **Gmail:** la cuenta necesita verificación en dos pasos y una **contraseña de aplicación**
  (Cuenta de Google → Seguridad → Contraseñas de aplicaciones). Esa contraseña va en `Email__Password`, nunca en el
  repositorio. Una cuenta gratuita envía unos 500 correos al día.
- `SENT` significa que Gmail **aceptó** el correo, no que llegó: si la dirección no existe, el rebote llega al buzón
  de la clínica y no cambia la fila.
- Los datos de prueba usan correos `.example`, que nunca se envían a un servidor real (quedan `FAILED` con
  `RESERVED_DOMAIN`). Para una demo, `Email__RedirectAllTo` manda todos los correos a un buzón propio.
- **En local**, el Mailpit de Supabase recibe los correos sin enviarlos a Internet: `appsettings.example.json` ya trae
  esa configuración (`127.0.0.1:54325`, sin TLS ni credenciales, `AllowReservedDomains=true`). Se ven en
  `http://127.0.0.1:54324`. El puerto SMTP lo expone el `config.toml` del repositorio de base de datos (requiere
  `supabase stop` y `supabase start` la primera vez).
- El correo lleva el nombre del paciente, la fecha, la hora y el odontólogo. No lleva el servicio, datos clínicos, el
  motivo de una cancelación ni enlaces. Los logs solo registran ids y códigos de error, nunca direcciones.

**Orden de despliegue:** aplicar primero la migración `notification_delivery` del repositorio de base de datos;
sin ella, el detalle de una cita responde 500.

## Credenciales de prueba

Son datos ficticios. Las cuentas existen en producción y en la base local cargada con el seed. **Contraseña de todas:** `Clinica2026!`

| Rol | Nombre | Correo |
|---|---|---|
| Administrador | Carlos Vargas | `admin@clinica.example` |
| Recepcionista | Lucía Prado | `recepcion@clinica.example` |
| Odontóloga | Dra. Ana Mora | `ana.mora@clinica.example` |
| Odontólogo | Dr. Luis Rojas | `luis.rojas@clinica.example` |
| Odontóloga | Dra. Marta Vega | `marta.vega@clinica.example` |
| Paciente | Sofía Castro | `sofia.castro@clinica.example` |
| Paciente | Mateo Jiménez | `mateo.jimenez@clinica.example` |

## Documentación de la API

La lista completa de las 44 operaciones, con sus parámetros y respuestas, está en [Scalar](https://ca-clinica-dental-api.delightfulplant-17665feb.eastus.azurecontainerapps.io/api/scalar/v1). Ahí mismo se pueden probar: inicie sesión con `POST /auth/login` y pegue el `accessToken` en la autenticación *Bearer*.

Todas las rutas empiezan con `/api/v1`. Salvo el estado del API, el inicio de sesión, el registro y la activación de cuentas, todas requieren el encabezado `Authorization: Bearer <token>`.

| Módulo | Rutas | Quién las usa |
|---|---|---|
| Sesión y cuentas | `/auth` | Todos; crear personal, solo administración |
| Usuarios | `/users` | Administración |
| Pacientes | `/patients` | Recepción y administración; `/patients/me`, el paciente |
| Servicios y especialidades | `/services`, `/specialties` | Consulta de servicios, cualquier usuario con sesión; lo demás, administración |
| Odontólogos | `/dentists` | Consulta, cualquier usuario con sesión; `/dentists/me`, el odontólogo; lo demás, administración |
| Citas | `/appointments` | Según el rol |
| Expediente clínico | `/appointments/{id}/medical-record`, `/patients/{id}/medical-records` | El odontólogo, con sus citas y pacientes |
| Reportes | `/reports` | Administración |

### Ejemplos

Siguen una cita desde que se agenda hasta que se atiende. Los ID pueden ser otros: consúltelos con `GET /services` y `GET /dentists`. Use una fecha futura en la que el odontólogo atienda.

**1. Iniciar sesión**

```bash
curl -X POST https://ca-clinica-dental-api.delightfulplant-17665feb.eastus.azurecontainerapps.io/api/v1/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"sofia.castro@clinica.example","password":"Clinica2026!"}'
```

```json
{
  "accessToken": "eyJhbGciOiJIUzI1NiIs…",
  "expiresAt": "2026-12-11T22:23:52.934073-06:00",
  "user": {
    "id": 7,
    "fullName": "Sofía Castro",
    "email": "sofia.castro@clinica.example",
    "role": "PATIENT",
    "patientId": 2,
    "dentistId": null
  }
}
```

**2. Ver los horarios disponibles** de un odontólogo para un servicio, cada 15 minutos:

```http
GET /api/v1/appointments/availability?dentistId=1&serviceId=2&date=2026-12-17
Authorization: Bearer <token del paciente>
```

```json
[
  { "time": "08:00", "available": true },
  { "time": "08:15", "available": true }
]
```

**3. Agendar la cita.** La hora va sin zona: es hora de Costa Rica. Un paciente agenda para sí mismo; recepción y administración agregan `patientId`.

```http
POST /api/v1/appointments
Authorization: Bearer <token del paciente>
Content-Type: application/json

{ "dentistId": 1, "serviceId": 2, "startsAt": "2026-12-17T10:00:00" }
```

Responde `201 Created`:

```json
{
  "id": 21,
  "patientId": 2,
  "patientName": "Sofía Castro",
  "dentistId": 1,
  "dentistName": "Dra. Ana Mora",
  "serviceId": 2,
  "serviceName": "Valoración inicial",
  "startsAt": "2026-12-17T10:00:00-06:00",
  "endsAt": "2026-12-17T10:30:00-06:00",
  "status": "PENDING",
  "priceSnapshot": 15000,
  "createdAt": "2026-12-11T20:23:53.479723-06:00"
}
```

**4. Confirmar y poner en atención.** Recepción confirma la cita y el odontólogo la inicia:

```http
PATCH /api/v1/appointments/21/status
Authorization: Bearer <token de recepción>
Content-Type: application/json

{ "status": "CONFIRMED" }
```

```http
PATCH /api/v1/appointments/21/status
Authorization: Bearer <token del odontólogo>
Content-Type: application/json

{ "status": "IN_PROGRESS" }
```

**5. Guardar el expediente clínico.** Completa la cita en la misma transacción. `physicalExam`, `diagnosis` y `treatmentPlan` son obligatorios; `symptoms`, `prescriptions` y `clinicalNotes`, opcionales.

```http
POST /api/v1/appointments/21/medical-record
Authorization: Bearer <token del odontólogo>
Content-Type: application/json

{
  "symptoms": "Sensibilidad al frío",
  "physicalExam": "Placa leve en molares inferiores",
  "diagnosis": "Gingivitis leve",
  "treatmentPlan": "Profilaxis y control en 6 meses"
}
```

Responde `201 Created` con el expediente. Los antecedentes del paciente se consultan con `GET /api/v1/patients/{id}/medical-records`.

**6. Consultar el reporte de citas** de un período. Acepta los filtros opcionales `dentistId`, `serviceId` y `status`.

```http
GET /api/v1/reports/appointments?from=2026-12-01&to=2026-12-31
Authorization: Bearer <token del administrador>
```

La respuesta trae los totales por estado, la serie por semana o mes y los desgloses por odontólogo y servicio. Fragmento:

```json
{
  "from": "2026-12-01",
  "to": "2026-12-31",
  "granularity": "WEEK",
  "totals": {
    "total": 21,
    "pending": 5,
    "confirmed": 4,
    "inProgress": 0,
    "completed": 8,
    "cancelled": 2,
    "noShow": 2
  }
}
```

### Errores

El mensaje para el usuario va en `title`. Los errores de validación agregan el detalle de cada campo en `errors`:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Hay datos inválidos en la solicitud.",
  "status": 400,
  "errors": {
    "StartsAt": ["La fecha y hora son obligatorias."]
  }
}
```

| Código | Cuándo |
|---|---|
| 400 | Faltan datos o no son válidos |
| 401 | No hay sesión, venció o la cuenta se desactivó |
| 403 | El rol no tiene permiso |
| 404 | El recurso no existe o no le corresponde al usuario |
| 409 | Choca con los datos actuales; por ejemplo, el espacio ya fue tomado |

### Estado de las notificaciones

Al agendar o cancelar una cita, el API deja el aviso en cola en la tabla `notifications`. El envío de los correos todavía está en desarrollo.

### Invitaciones al portal

Recepción registra la ficha de un paciente sin crearle una cuenta. Para darle acceso, `POST /api/v1/patients/{id}/invitation` genera un enlace de un solo uso que vence a las 24 horas. El paciente define su correo y contraseña con `POST /api/v1/auth/activate-patient`. La base solo guarda el SHA-256 del enlace, y generar otro anula el anterior.

## Estructura

```
clinica-dental-api-cloud/
├── .github/workflows/              # CI, despliegue y regla dev → main
├── infra/azure/README.md           # Guía para crear los recursos de Azure
├── clinica-dental-api-cloud.sln
├── clinica-dental-api-cloud.Tests/ # Pruebas unitarias (reglas de estado, disponibilidad, notificaciones)
└── clinica-dental-api-cloud/
    ├── Controllers/                # Endpoints: rutas, roles y documentación
    ├── Services/                   # Reglas de negocio y transacciones
    ├── Data/                       # DbContext y entidades, generados desde la base
    ├── DTOs/                       # Datos de entrada (con validación) y de salida
    ├── Errors/                     # Errores como ProblemDetails
    ├── Program.cs                  # Configuración: conexión, JWT, CORS, OpenAPI
    └── Dockerfile
```

## Problemas comunes

| Síntoma | Causa y solución |
|---|---|
| El API no arranca y menciona la cadena de conexión o la clave JWT | Falta `ConnectionStrings__ClinicaDental` o `Jwt__Key`, o la clave tiene menos de 32 bytes |
| El API no arranca y menciona `Email__...` | `Notifications__Enabled=true` sin la configuración de correo completa; el mensaje dice qué variable falta |
| Las notificaciones se quedan en `PENDING` | `Notifications__Enabled` está en `false`, o el log dice "No se pudo conectar con el servidor de correo": revise la contraseña de aplicación o que Mailpit exponga el puerto 54325 |
| El frontend muestra "No se pudo conectar con el servidor" y la consola del navegador menciona CORS | Agregue el origen del frontend en `Cors__AllowedOrigins__0` y reinicie el API |
| No conecta a Supabase | Use el *transaction pooler* (puerto 6543) y no la conexión directa |
| `dotnet test` falla en Windows con `0x800711C7` | El control de aplicaciones de Windows bloquea la DLL recién compilada. Corra las pruebas en un contenedor con la imagen `mcr.microsoft.com/dotnet/sdk:10.0` |

## Uso de IA generativa

Durante el desarrollo del proyecto el equipo utilizó herramientas de inteligencia artificial generativa como apoyo técnico:

- **Herramientas utilizadas:** Claude (Anthropic) y Google Gemini / Antigravity.
- **Áreas en las que se utilizaron:**
  - Apoyo en la estructura inicial de controladores, servicios, DTOs y hooks de React siguiendo el modelo de datos diseñado por el equipo.
  - Generación y ampliación de pruebas unitarias (xUnit en el API y pruebas nativas de Node en el frontend) y validaciones de bordes (zonas horarias, concurrencia y reglas de negocio).
  - Revisión de código, optimización de Dockerfiles (`< 200 MB`), configuración de pipelines CI/CD en GitHub Actions y despliegue en Azure.
  - Redacción y revisión de documentación técnica.
- **Declaración de comprensión y responsabilidad:** Todo el código, las configuraciones y la documentación generados con apoyo de IA fueron revisados, adaptados a las reglas de negocio del proyecto, probados y verificados por los integrantes del equipo. Cada integrante comprende la arquitectura y el funcionamiento de los módulos entregados y asume la responsabilidad técnica del sistema para su defensa.
