# Isolated simulated card checkout

Simulated checkout is off by default. The test workflow enables it only in the payment and administrator jobs, using an isolated PostgreSQL database, the development frontend on port 3011, and the development API on port 5266.

The API accepts a checkout attempt UUID and a test-card choice of approved, declined, or cancelled. Prices and account ownership come from the backend. The request accepts no cardholder data. Project ownership and verified account status are checked before a row transaction records the result. Repeating an attempt returns its existing outcome. Only one successful payment is allowed per project.

The history API exposes the simulated status and a simulated confirmation receipt. The administrator transaction list identifies these rows. The project entitlement applies only when simulation is enabled. The same isolated database contains the order history, so it should be recreated or restored from isolated fixtures. The simulator is rejected at startup outside development, against other database names, or when PayHere checkout, notifications, or refunds are enabled.
