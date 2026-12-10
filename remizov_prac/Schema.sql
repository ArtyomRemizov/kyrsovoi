CREATE TABLE IF NOT EXISTS metadata (
    id INT PRIMARY KEY,
    schema_version INT NOT NULL
) ENGINE=InnoDB;
CREATE TABLE IF NOT EXISTS users (
    id INT AUTO_INCREMENT PRIMARY KEY,
    name VARCHAR(90) NOT NULL,
    role INT NOT NULL CHECK (role BETWEEN 1 AND 3),
    login VARCHAR(30) NOT NULL UNIQUE,
    password VARBINARY(48) NOT NULL
) ENGINE=InnoDB;
CREATE TABLE IF NOT EXISTS categories (
    id INT AUTO_INCREMENT PRIMARY KEY,
    name VARCHAR(70) NOT NULL,
    name_key VARCHAR(70) NOT NULL UNIQUE
) ENGINE=InnoDB;
CREATE TABLE IF NOT EXISTS products (
    id INT AUTO_INCREMENT PRIMARY KEY,
    sku VARCHAR(24) NOT NULL UNIQUE,
    name VARCHAR(100) NOT NULL,
    category_id INT NOT NULL,
    size_label VARCHAR(16) NOT NULL,
    description VARCHAR(500) NOT NULL,
    stock INT NOT NULL CHECK (stock >= 0),
    price INT NOT NULL CHECK (price > 0),
    image MEDIUMBLOB,
    FOREIGN KEY (category_id) REFERENCES categories(id)
) ENGINE=InnoDB;
CREATE TABLE IF NOT EXISTS clients (
    id INT AUTO_INCREMENT PRIMARY KEY,
    name VARCHAR(90) NOT NULL,
    phone VARCHAR(12) NOT NULL
) ENGINE=InnoDB;
CREATE TABLE IF NOT EXISTS orders (
    id INT AUTO_INCREMENT PRIMARY KEY,
    client_id INT NOT NULL,
    seller_id INT NOT NULL,
    order_date DATE NOT NULL,
    paid_date DATE,
    status INT NOT NULL CHECK (status BETWEEN 1 AND 4),
    discount INT NOT NULL CHECK (discount BETWEEN 0 AND 100),
    subtotal BIGINT NOT NULL CHECK (subtotal >= 0),
    total BIGINT NOT NULL,
    CHECK (total BETWEEN 0 AND subtotal),
    FOREIGN KEY (client_id) REFERENCES clients(id),
    FOREIGN KEY (seller_id) REFERENCES users(id)
) ENGINE=InnoDB;
CREATE TABLE IF NOT EXISTS order_items (
    id INT AUTO_INCREMENT PRIMARY KEY,
    order_id INT NOT NULL,
    product_id INT NOT NULL,
    sku VARCHAR(24) NOT NULL,
    name VARCHAR(100) NOT NULL,
    size_label VARCHAR(16) NOT NULL,
    quantity INT NOT NULL CHECK (quantity > 0),
    price INT NOT NULL CHECK (price > 0),
    FOREIGN KEY (order_id) REFERENCES orders(id),
    FOREIGN KEY (product_id) REFERENCES products(id)
) ENGINE=InnoDB;
