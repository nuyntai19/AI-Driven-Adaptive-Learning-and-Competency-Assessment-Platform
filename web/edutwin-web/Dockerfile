# Build stage
FROM node:22-alpine AS build
WORKDIR /app
# Only copy package files first for caching
COPY package.json package-lock.json ./
# Must use npm ci per specification P02-T02
RUN npm ci

# Copy source and build
COPY . .
RUN npm run build && test -s dist/index.html

# Production stage
FROM nginx:alpine
# Remove default nginx config
RUN rm /etc/nginx/conf.d/default.conf
# Copy custom nginx config
COPY nginx.conf /etc/nginx/conf.d/
# Copy built assets
COPY --from=build /app/dist /usr/share/nginx/html
RUN test -s /usr/share/nginx/html/index.html

EXPOSE 80
CMD ["nginx", "-g", "daemon off;"]
