# The client for the home server: built for /pryvit/ and served by Nginx, which also forwards the API.
# The Entra settings come from .env; only the API address differs from the Azure build.
FROM node:24-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN VITE_API_URL=/pryvit/api npm run build -- --base=/pryvit/

FROM nginx:1-alpine
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html/pryvit
