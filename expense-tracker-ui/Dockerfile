# Build stage
FROM node:26-alpine@sha256:5f34ae846dc28d3666d2929d94301a3cf79ca946c36f467525ee869dfb171e33 AS build
ARG VCS_REF=unknown
ENV BUILD_REVISION=$VCS_REF
WORKDIR /app

COPY package.json package-lock.json ./
RUN npm ci --ignore-scripts

COPY . ./
RUN npm run build

# Distribution stage — thin Alpine image holding compiled assets.
# In production, docker-compose uses this as a one-shot init container to
# populate the Nginx static directory (see deploy.md).
FROM alpine:3.25@sha256:deacde40308b959536d03736c06b3d40e090189155a25fe244ec5c606cf9dc2e
COPY --from=build /app/dist /app/dist
CMD ["sh", "-c", "cp -r /app/dist/. ${DEST:-/srv} && echo 'UI assets copied.'"]

