# Despliegue gratuito: Render + Cloudflare Pages

Guía para publicar el sistema sin costo y sin tarjeta. Los workflows ya están en los repositorios; esta guía deja
listo lo que ellos necesitan. Se hace **una sola vez**.

| Pieza | Dónde corre | Cómo se despliega |
|---|---|---|
| Base de datos | Supabase (ya existe) | Migraciones del repositorio `clinica-dental-cloud` |
| API | Render, plan Free | `.github/workflows/deploy.yml` de este repositorio: publica la imagen en GHCR y pide a Render que la despliegue |
| Frontend | Cloudflare Pages, plan Free | `.github/workflows/deploy.yml` del repositorio web: compila con la URL del API y sube `dist` |

Los dos workflows corren en cada push a `main` (o a mano desde la pestaña Actions). Mientras falten las
variables de esta guía, el paso de despliegue se salta sin fallar.

Ningún secreto se sube al repositorio: la cadena de conexión y la clave JWT se escriben solo en Render, y los
tokens solo en los secretos de GitHub.

## 1. Publicar la primera imagen

Render despliega la imagen de GHCR, así que primero tiene que existir:

1. Fusionar a `main` el PR que agrega `deploy.yml`. El job **Publicar imagen en GHCR** sube
   `ghcr.io/diegoalru/clinica-dental-api-cloud` (el de Render se salta).
2. El dueño del repositorio revisa que la imagen sea pública: en GitHub, **Packages → clinica-dental-api-cloud →
   Package settings → Change visibility → Public**. La imagen no contiene secretos, y así Render la descarga sin
   credenciales.

## 2. API en Render

1. Crear la cuenta en <https://render.com> con **Sign up with GitHub**.
2. **New → Web Service → Existing Image**, imagen `ghcr.io/diegoalru/clinica-dental-api-cloud:latest`.
3. Configurar:
   - **Name:** `clinica-dental-api` (la URL queda `https://clinica-dental-api.onrender.com`; si el nombre está
     ocupado, Render agrega letras al final).
   - **Region:** Virginia (US East), la más cercana a Supabase (us-east-1).
   - **Instance Type:** Free.
   - **Environment Variables:**

     | Nombre | Valor |
     |---|---|
     | `PORT` | `8080` (el puerto del contenedor) |
     | `ConnectionStrings__ClinicaDental` | Cadena del **Transaction pooler** de Supabase (puerto 6543, ver el README del API) |
     | `Jwt__Key` | Clave aleatoria de al menos 32 caracteres, **distinta** de la que usa cada uno en local |
     | `Cors__AllowedOrigins__0` | La URL del frontend (paso 3). Mientras no exista, dejar `http://localhost:5173` |

   - **Advanced → Health Check Path:** `/api/v1/health`.
4. **Deploy Web Service**. Cuando termine, comprobar en el navegador `https://<servicio>.onrender.com/api/v1/health`:
   debe responder `{"status":"ok"}`.
5. En **Settings → Deploy Hook**, copiar la URL. Es secreta: quien la tenga puede desplegar.

## 3. Frontend en Cloudflare Pages

1. Crear la cuenta en <https://dash.cloudflare.com/sign-up> (gratis).
2. Crear el proyecto desde PowerShell (abre el navegador para autorizar):

   ```powershell
   npx wrangler login
   npx wrangler pages project create clinica-dental --production-branch=main
   npx wrangler whoami
   ```

   La URL queda `https://clinica-dental.pages.dev` (si el nombre está ocupado, usar otro y anotarlo).
   `whoami` muestra el **Account ID**.
3. Crear un token para GitHub: **My Profile → API Tokens → Create Token → Create Custom Token**, con el permiso
   **Account → Cloudflare Pages → Edit**. Copiarlo; Cloudflare lo muestra una sola vez.
4. Volver a Render y cambiar `Cors__AllowedOrigins__0` por la URL del frontend, sin `/` al final
   (`https://clinica-dental.pages.dev`). Render reinicia el servicio solo.

## 4. Configurar los repositorios

En GitHub, **Settings → Secrets and variables → Actions** (necesita rol de administrador en el repositorio):

**Repositorio del API** (`clinica-dental-api-cloud`)

| Tipo | Nombre | Valor |
|---|---|---|
| Secret | `RENDER_DEPLOY_HOOK_URL` | URL del deploy hook (paso 2.5) |
| Variable | `API_URL` | `https://<servicio>.onrender.com`, sin `/` al final |

**Repositorio web** (`clinica-dental-web-cloud`)

| Tipo | Nombre | Valor |
|---|---|---|
| Secret | `CLOUDFLARE_API_TOKEN` | Token del paso 3.3 |
| Secret | `CLOUDFLARE_ACCOUNT_ID` | Account ID del paso 3.2 |
| Variable | `CLOUDFLARE_PROJECT_NAME` | `clinica-dental` (o el nombre que se haya usado) |
| Variable | `API_BASE_URL` | `https://<servicio>.onrender.com/api/v1` |

## 5. Primer despliegue

En cada repositorio: **Actions → Despliegue → Run workflow** sobre `main`. Después, cada fusión a `main`
despliega sola.

Comprobación: abrir la URL de Cloudflare Pages, iniciar sesión con un usuario de prueba y reservar una cita.

## Límites del plan gratuito

- **Render Free** duerme el API después de 15 minutos sin uso; el primer request lo despierta y tarda cerca de un
  minuto. Antes de una exposición, abrir `/api/v1/health` unos minutos antes. Incluye 750 horas al mes, suficiente
  para un servicio encendido todo el mes.
- **Cloudflare Pages Free** no tiene límite de visitas para un sitio estático.
- **Supabase Free** pausa el proyecto después de 7 días sin actividad; se reactiva desde su panel.
- Si Render o Cloudflare llegaran a pedir tarjeta para el plan gratuito, no ingresarla y avisar al equipo.
