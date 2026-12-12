# Despliegue en Azure

Guía para quien crea los recursos con su cuenta de **Azure for Students**. Los workflows ya están en los
repositorios; esta guía deja listo lo que ellos necesitan. Se hace **una sola vez**.

| Pieza | Dónde corre | Cómo se despliega |
|---|---|---|
| Base de datos | Supabase (ya existe) | Migraciones del repositorio `clinica-dental-cloud` |
| API | Azure Container Apps | `.github/workflows/deploy.yml` de este repositorio: publica la imagen en GHCR y actualiza la Container App |
| Recordatorios por correo | Azure Container Apps Job (cada 5 minutos, la misma imagen del API) | El mismo `deploy.yml` actualiza su imagen (sección 6) |
| Frontend | Azure Static Web Apps (plan Free) | `.github/workflows/deploy.yml` del repositorio web: compila con la URL del API y sube `dist` |

Los dos workflows corren en cada push a `main` (o a mano desde la pestaña Actions). Mientras falten las
variables de esta guía, el paso de Azure se salta sin fallar.

## Requisitos

- Cuenta de Azure for Students activa y [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) instalada.
- Permiso de administrador en los repositorios `clinica-dental-api-cloud` y `clinica-dental-web-cloud` para crear
  secretos y variables (o pedírselo al dueño).

Los comandos son de PowerShell. Los valores entre `< >` se reemplazan; **ninguna contraseña se sube al repositorio**.

## 1. Publicar la primera imagen

La Container App se crea a partir de la imagen de GHCR, así que primero tiene que existir:

1. Fusionar a `main` el PR que agrega `deploy.yml`. El job **Publicar imagen en GHCR** sube
   `ghcr.io/diegoalru/clinica-dental-api-cloud` (el de Azure se salta).
2. El dueño del repositorio la hace pública: en GitHub, **Packages → clinica-dental-api-cloud → Package settings →
   Change visibility → Public**. La imagen no contiene secretos (la cadena de conexión y la clave JWT se dan como
   variables en Azure), y así Azure la descarga sin credenciales.

## 2. Crear los recursos

```powershell
az login
az extension add --name containerapp --upgrade
az provider register --namespace Microsoft.App
az provider register --namespace Microsoft.OperationalInsights

$RG  = "rg-clinica-dental"          # todo el proyecto en un grupo: al final se borra de una vez
$LOC = "eastus"                     # misma zona que Supabase (us-east-1)
$CAE = "cae-clinica-dental"
$API = "ca-clinica-dental-api"
$SWA = "swa-clinica-dental-web"

az group create --name $RG --location $LOC
az containerapp env create --name $CAE --resource-group $RG --location $LOC
```

**API (Container App):** réplicas mínimas en 0 para no gastar crédito cuando nadie la usa. La cadena de conexión
es la del **Transaction pooler** de Supabase (puerto 6543, ver el README del API).

```powershell
az containerapp create --name $API --resource-group $RG --environment $CAE `
  --image ghcr.io/diegoalru/clinica-dental-api-cloud:latest `
  --target-port 8080 --ingress external `
  --min-replicas 0 --max-replicas 1 --cpu 0.25 --memory 0.5Gi `
  --secrets "conexion=<cadena de conexión de Supabase>" "jwt-key=<clave aleatoria de al menos 32 caracteres>" `
  --env-vars "ConnectionStrings__ClinicaDental=secretref:conexion" "Jwt__Key=secretref:jwt-key"

$API_URL = "https://" + (az containerapp show --name $API --resource-group $RG `
  --query properties.configuration.ingress.fqdn --output tsv)
curl.exe "$API_URL/api/v1/health"   # debe responder {"status":"ok"}
```

La clave JWT de producción debe ser **distinta** de la que usa cada uno en local.

**Frontend (Static Web App):** Static Web Apps solo existe en algunas regiones y la política de Azure for Students
limita cuáles se pueden usar. En la suscripción del proyecto se permiten `centralus`, `eastus`, `southcentralus`,
`mexicocentral` y `chilecentral`, así que se usa `centralus` (`eastus2` está bloqueada). Para ver las de otra
suscripción: `az policy assignment list --query "[].parameters.listOfAllowedLocations.value"`.

```powershell
az staticwebapp create --name $SWA --resource-group $RG --location centralus --sku Free
$WEB_URL = "https://" + (az staticwebapp show --name $SWA --resource-group $RG --query defaultHostname --output tsv)

# El API solo acepta solicitudes del frontend publicado
az containerapp update --name $API --resource-group $RG --set-env-vars "Cors__AllowedOrigins__0=$WEB_URL"
```

## 3. Permitir que GitHub despliegue el API (OIDC)

GitHub inicia sesión en Azure con una identidad federada: no se guarda ninguna contraseña, solo tres
identificadores.

```powershell
$SUB    = az account show --query id --output tsv
$TENANT = az account show --query tenantId --output tsv
$APP_ID = az ad app create --display-name "github-clinica-dental-api" --query appId --output tsv
az ad sp create --id $APP_ID

# Solo puede tocar el grupo de recursos del proyecto
az role assignment create --assignee $APP_ID --role Contributor `
  --scope "/subscriptions/$SUB/resourceGroups/$RG"

# Solo el ambiente "production" de este repositorio puede usar la identidad.
# El subject lleva los ID numéricos del dueño y del repositorio (ver la nota de abajo).
@'
{
  "name": "github-production",
  "issuer": "https://token.actions.githubusercontent.com",
  "subject": "repo:Diegoalru@43016665/clinica-dental-api-cloud@1427339132:environment:production",
  "audiences": ["api://AzureADTokenExchange"]
}
'@ | Set-Content credential.json
az ad app federated-credential create --id $APP_ID --parameters credential.json
Remove-Item credential.json

"AZURE_CLIENT_ID=$APP_ID"; "AZURE_TENANT_ID=$TENANT"; "AZURE_SUBSCRIPTION_ID=$SUB"
```

**Sobre el `subject`:** Azure solo acepta el inicio de sesión si coincide exactamente con el que envía GitHub. Este
repositorio usa el formato inmutable, `repo:<dueño>@<id>/<repo>@<id>:environment:production`, y no el clásico sin
ID. Si no coincide, el paso `azure/login` falla con `AADSTS700213` y el mensaje muestra el `subject` recibido. El
prefijo correcto (`sub_claim_prefix`) se consulta así:

```powershell
gh api repos/Diegoalru/clinica-dental-api-cloud/actions/oidc/customization/sub
```

Si el tenant de la universidad no deja crear la aplicación (`az ad app create` responde con un error de
permisos), ver **Plan B** al final.

## 4. Configurar los repositorios

En GitHub, **Settings → Secrets and variables → Actions**:

**Repositorio del API** (`clinica-dental-api-cloud`)

| Tipo | Nombre | Valor |
|---|---|---|
| Secret | `AZURE_CLIENT_ID` | `$APP_ID` del paso 3 |
| Secret | `AZURE_TENANT_ID` | `$TENANT` |
| Secret | `AZURE_SUBSCRIPTION_ID` | `$SUB` |
| Variable | `AZURE_RESOURCE_GROUP` | `rg-clinica-dental` |
| Variable | `AZURE_CONTAINER_APP` | `ca-clinica-dental-api` |

**Repositorio web** (`clinica-dental-web-cloud`)

| Tipo | Nombre | Valor |
|---|---|---|
| Secret | `AZURE_STATIC_WEB_APPS_API_TOKEN` | Salida de `az staticwebapp secrets list --name $SWA --resource-group $RG --query properties.apiKey --output tsv` |
| Variable | `API_BASE_URL` | `$API_URL/api/v1` (por ejemplo `https://ca-clinica-dental-api.<...>.eastus.azurecontainerapps.io/api/v1`) |

## 5. Primer despliegue

En cada repositorio: **Actions → Despliegue → Run workflow** sobre `main`. Después, cada fusión a `main`
despliega sola.

Comprobación: abrir `$WEB_URL`, iniciar sesión con un usuario de prueba y reservar una cita.

## 6. Correos de las citas

Los correos salen por Gmail SMTP desde la cuenta `clinica.contact.client@gmail.com`:

- **El API** envía la confirmación y el aviso de cancelación en segundos, al guardar la cita.
- **Un job programado** envía los recordatorios. Hace falta porque, con réplicas mínimas en 0, el API se apaga
  cuando nadie lo usa. Es la misma imagen del API con el argumento `--dispatch-notifications`: envía lo vencido y
  termina.

**Antes de empezar:** aplicar en Supabase la migración `notification_delivery` del repositorio de base de datos
(`supabase db push`).

**Contraseña de aplicación de Gmail.** En la cuenta de Google: **Seguridad → Verificación en dos pasos** (debe estar
activa) y después **Contraseñas de aplicaciones**. Se crea una para "Clínica Dental API" y se copia el código de 16
letras. Es la única contraseña que usa el API; la normal de la cuenta nunca se configura.

**API:** se agrega el secreto y se activan los correos.

```powershell
$GMAIL = "clinica.contact.client@gmail.com"
az containerapp secret set --name $API --resource-group $RG --secrets "email-password=<contraseña de aplicación>"
az containerapp update --name $API --resource-group $RG --set-env-vars `
  "Email__Username=$GMAIL" "Email__FromAddress=$GMAIL" "Email__Password=secretref:email-password" `
  "Notifications__Enabled=true"
```

**Job de recordatorios:** cada 5 minutos. Solo necesita la base y el correo, no la clave JWT. `--args` va con `=`
porque, sin él, `az` lee el valor como una opción propia.

```powershell
$JOB = "caj-clinica-dental-notificaciones"
az containerapp job create --name $JOB --resource-group $RG --environment $CAE `
  --trigger-type Schedule --cron-expression "*/5 * * * *" `
  --parallelism 1 --replica-completion-count 1 --replica-timeout 240 --replica-retry-limit 0 `
  --cpu 0.25 --memory 0.5Gi `
  --image ghcr.io/diegoalru/clinica-dental-api-cloud:latest --args="--dispatch-notifications" `
  --secrets "conexion=<cadena de conexión de Supabase>" "email-password=<contraseña de aplicación>" `
  --env-vars "ConnectionStrings__ClinicaDental=secretref:conexion" "Email__Password=secretref:email-password" `
             "Email__Username=$GMAIL" "Email__FromAddress=$GMAIL"
```

Cada ejecución dura unos segundos, así que el costo es mínimo. Una ejecución que no pudo enviar (contraseña
incorrecta, límite diario de Gmail) termina con código 1 y aparece como fallida en **Execution history** del job.

En GitHub, en el repositorio del API, se crea la variable `AZURE_NOTIFICATIONS_JOB` = `caj-clinica-dental-notificaciones`.
Con ella, `deploy.yml` actualiza también la imagen del job en cada despliegue.

**Primera ejecución con los datos de prueba.** La base de la nube tiene las notificaciones del seed:

- las de citas que ya pasaron quedan `CANCELLED`;
- las de citas futuras van a correos `.example`, que no existen, y quedan `FAILED` con el motivo `RESERVED_DOMAIN`.

Ningún correo sale a una dirección de prueba.

**Para una demo** sin escribir a pacientes reales, se puede mandar todo a un buzón propio:

```powershell
az containerapp update --name $API --resource-group $RG --set-env-vars "Email__RedirectAllTo=<buzón de prueba>"
```

(y lo mismo en el job con `az containerapp job update`). Para volver a la normalidad: `--remove-env-vars
Email__RedirectAllTo`.

## Costos

- Crear una **alerta de presupuesto** en el portal (Cost Management → Budgets), por ejemplo de USD 20 con avisos al 50 % y 80 %.
- Container Apps con réplicas mínimas en 0 casi no consume; el primer request después de un rato inactivo tarda
  unos segundos (arranque en frío). Antes de una exposición, abrir la app unos minutos antes.
- Static Web Apps Free no cuesta.
- Al terminar el curso: `az group delete --name rg-clinica-dental` borra todo.

## Plan B: sin OIDC

Si la universidad no permite crear la aplicación del paso 3, el workflow sigue publicando la imagen en GHCR y el
despliegue del API se hace a mano después de cada fusión a `main`:

```powershell
az containerapp update --name ca-clinica-dental-api --resource-group rg-clinica-dental `
  --image ghcr.io/diegoalru/clinica-dental-api-cloud:<sha del commit>
```

En ese caso no se crean las variables `AZURE_*` del API y el job de Azure se sigue saltando. El frontend no se ve
afectado: Static Web Apps usa su propio token.
