# Clínica Dental — API

API REST del sistema web para consultorios dentales: autenticación, catálogo de servicios, odontólogos y agenda de citas.

Proyecto del curso Desarrollo de Aplicaciones para la Computación en la Nube (III C 2026).

## Repositorios del sistema

| Repositorio | Contenido |
|---|---|
| [clinica-dental-cloud](https://github.com/durena-dev/clinica-dental-cloud) | Base de datos: migraciones, datos de prueba y documentación (DER, flujos, arquitectura) |
| **clinica-dental-api-cloud** (este) | API REST en .NET |
| [clinica-dental-web-cloud](https://github.com/Diegoalru/clinica-dental-web-cloud) | Frontend en React |

## Tecnologías

- .NET 10 (ASP.NET Core Web API)
- Entity Framework Core 10 con Npgsql (PostgreSQL)
- Autenticación con JWT
- Contraseñas con BCrypt (BCrypt.Net-Next)
- Documentación interactiva con Scalar
- Base de datos PostgreSQL en Supabase

El esquema de la base de datos **no** se define en este repositorio: vive en las migraciones de `clinica-dental-cloud`. El API solo lo mapea; no crea ni modifica tablas.

## Requisitos

- [.NET SDK 10](https://dotnet.microsoft.com/download)
- Acceso a la base de datos: la de Supabase o una local levantada con Supabase CLI desde el repositorio `clinica-dental-cloud`

## Configuración

El repositorio no incluye secretos. El API lee su configuración de variables de entorno (también puede usarse `appsettings.example.json` como guía de los valores esperados).

| Variable | Descripción | Ejemplo |
|---|---|---|
| `ConnectionStrings__ClinicaDental` | Cadena de conexión a PostgreSQL | Ver abajo |
| `Jwt__Key` | Clave para firmar los tokens (mínimo 32 caracteres, aleatoria) | — |
| `Cors__AllowedOrigins__0` | Origen del frontend autorizado | `http://localhost:5173` |
| `Notifications__Enabled` | Envía los correos de las citas desde el API (por defecto `false`) | `true` |
| `Email__Username` / `Email__FromAddress` | Cuenta de Gmail que envía los correos (con Gmail deben ser iguales) | `clinica.contact.client@gmail.com` |
| `Email__Password` | **Secreto.** Contraseña de aplicación de esa cuenta | — |
| `Email__Host` / `Email__Port` / `Email__Security` | Servidor SMTP. Por defecto Gmail: `smtp.gmail.com`, `587`, `StartTls` | `127.0.0.1`, `54325`, `None` (Mailpit local) |

Las demás opciones (`Email__RedirectAllTo`, `Notifications__ReminderHoursBefore`, `Notifications__MaxRetries`...) están
en [.env.example](.env.example) y en la sección [Correos de las citas](#correos-de-las-citas).

**Cadena de conexión:**

- Base local (Supabase CLI): `Host=127.0.0.1;Port=54322;Database=postgres;Username=postgres;Password=postgres`
- Base en Supabase: se utiliza el **Transaction pooler** (puerto 6543) para garantizar compatibilidad con IPv4 y entornos de contenedores (Docker/Azure): `Host=aws-0-us-east-1.pooler.supabase.com;Port=6543;Database=postgres;Username=postgres.<project-ref>;Password=<contraseña>;SSL Mode=Require;Trust Server Certificate=true;No Reset On Close=true`. La contraseña la comparte el equipo por un canal privado; nunca se sube al repositorio.

En Windows (PowerShell) se pueden guardar como variables de usuario:

```powershell
[Environment]::SetEnvironmentVariable("ConnectionStrings__ClinicaDental", '<cadena de conexión>', "User")
[Environment]::SetEnvironmentVariable("Jwt__Key", '<clave aleatoria>', "User")
[Environment]::SetEnvironmentVariable("Cors__AllowedOrigins__0", "http://localhost:5173", "User")
```

Después de configurarlas, cierre y vuelva a abrir la terminal para que el API las lea.

## Ejecución local

```powershell
git clone https://github.com/Diegoalru/clinica-dental-api-cloud.git
cd clinica-dental-api-cloud
dotnet run --project clinica-dental-api-cloud
```

El API queda disponible en `http://localhost:5125`. Todas las rutas comienzan con `/api/v1`.

La documentación interactiva con Scalar, con la lista completa de endpoints, está en `http://localhost:5125/api/scalar/v1`.

### Ejecución con Docker

El API cuenta con un Dockerfile optimizado basado en imágenes *chiseled* de .NET (< 140 MB).

Construcción de la imagen (desde la raíz de este repositorio):

```powershell
docker build -t clinica-dental-api -f clinica-dental-api-cloud/Dockerfile .
```

Ejecución del contenedor:

```powershell
docker run -d --name clinica-api -p 5125:8080 `
  -e ConnectionStrings__ClinicaDental="<cadena de conexión>" `
  -e Jwt__Key="<clave aleatoria de al menos 32 caracteres>" `
  -e Cors__AllowedOrigins__0="http://localhost:5173" `
  clinica-dental-api
```

También puede levantarse junto con todo el sistema usando Docker Compose desde la raíz del workspace:

```powershell
docker compose up -d api
```

## Pruebas

```powershell
dotnet test
```

## Autenticación

| Método | Ruta | Descripción |
|---|---|---|
| POST | `/api/v1/auth/login` | Recibe correo y contraseña; devuelve un token JWT y los datos del usuario |
| GET | `/api/v1/auth/me` | Devuelve el usuario autenticado (requiere el token) |

Las demás rutas requieren el encabezado `Authorization: Bearer <token>`.

### Fichas de pacientes

Recepción y administración pueden consultar `GET /api/v1/patients?search=`, abrir
`GET /api/v1/patients/{id}`, crear `POST /api/v1/patients` y editar
`PUT /api/v1/patients/{id}`. El alta guarda solo una ficha en `patients`, con
`id_user = NULL`: no crea credenciales ni envía invitaciones. La identificación
se normaliza y no se admiten duplicados (409); el consentimiento registrado
conserva su fecha al editar. El paciente con sesión consulta su propia ficha
mediante `GET /api/v1/patients/me`.

Para activar el portal de una ficha sin cuenta, el personal solicita
`POST /api/v1/patients/{id}/invitation`. El API devuelve un token aleatorio una
sola vez, válido por 24 horas; solo guarda su SHA-256 en la tabla interna
`app_private.patient_invitations`. Generar otro enlace revoca el anterior.
Recepción entrega el enlace al paciente por un canal acordado. El paciente
define su correo y contraseña mediante `POST /api/v1/auth/activate-patient`;
la cuenta, el vínculo con la ficha y el consumo del token se guardan en una
misma transacción. El registro público `/auth/register` sigue creando cuentas
para pacientes nuevos, pero ya no puede reclamar una ficha clínica existente
con solo conocer identificación y correo.

**Orden de despliegue:** aplicar primero la migración `patient_invitations`
del repositorio de base de datos, después publicar la API y el frontend.

### Expediente clínico

Solo para el rol `DENTIST`, y cada odontólogo se limita a sus citas y pacientes:

| Método | Ruta | Descripción |
|---|---|---|
| POST | `/api/v1/appointments/{id}/medical-record` | Guarda el expediente de una cita en atención, la pasa a `COMPLETED` y lo anota en la bitácora, en una transacción |
| GET | `/api/v1/appointments/{id}/medical-record` | Expediente de una cita |
| GET | `/api/v1/patients/{id}/medical-records` | Antecedentes del paciente, del más reciente al más antiguo |

`physicalExam`, `diagnosis` y `treatmentPlan` son obligatorios. Una cita que ya
tiene expediente, o que no está en atención, responde 409.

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

Datos ficticios de demostración. Las cuentas existen en la base de datos en la nube y en la base local cargada con el seed.

**Contraseña de todas las cuentas:** `Clinica2026!`

| Rol | Nombre | Correo |
|---|---|---|
| Administrador | Carlos Vargas | admin@clinica.example |
| Recepcionista | Lucía Prado | recepcion@clinica.example |
| Odontóloga | Dra. Ana Mora | ana.mora@clinica.example |
| Odontólogo | Dr. Luis Rojas | luis.rojas@clinica.example |
| Odontóloga | Dra. Marta Vega | marta.vega@clinica.example |
| Paciente | Sofía Castro | sofia.castro@clinica.example |
| Paciente | Mateo Jiménez | mateo.jimenez@clinica.example |

## Estructura

```
clinica-dental-api-cloud/
├── clinica-dental-api-cloud.sln
├── clinica-dental-api-cloud.Tests/   # Pruebas unitarias (reglas de estado, disponibilidad, notificaciones)
└── clinica-dental-api-cloud/
    ├── Controllers/      # Endpoints
    ├── Services/         # Lógica de negocio
    ├── Data/             # DbContext y entidades (mapeo de las tablas)
    ├── DTOs/             # Objetos de entrada y salida
    ├── Program.cs        # Configuración: conexión, JWT, CORS, Scalar
    └── Dockerfile
```

## Problemas comunes

| Síntoma | Causa y solución |
|---|---|
| El API no arranca y menciona la cadena de conexión o la clave JWT | Falta `ConnectionStrings__ClinicaDental` o `Jwt__Key` |
| El API no arranca y menciona `Email__...` | `Notifications__Enabled=true` sin la configuración de correo completa; el mensaje dice qué variable falta |
| Las notificaciones se quedan en `PENDING` | `Notifications__Enabled` está en `false`, o el log dice "No se pudo conectar con el servidor de correo": revise la contraseña de aplicación o que Mailpit exponga el puerto 54325 |
| El frontend muestra "No se pudo conectar con el servidor" y la consola del navegador menciona CORS | Falta `Cors__AllowedOrigins__0` con el origen del frontend; configúrela y reinicie el API |
| No conecta a Supabase | Use el **Transaction pooler** (puerto 6543, no 5432) y verifique `SSL Mode=Require;Trust Server Certificate=true`. La conexión directa (puerto 5432) es solo IPv6 y falla en redes sin soporte IPv6 |
