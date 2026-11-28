-- Run as the schema initializer after Init.sql.
GRANT SELECT, INSERT, DELETE ON TABLE public.customers, public.vehicles
    TO mecanica_atendimento_app;
GRANT UPDATE (name, phone, email) ON TABLE public.customers
    TO mecanica_atendimento_app;
GRANT UPDATE (brand, model, year) ON TABLE public.vehicles
    TO mecanica_atendimento_app;
GRANT SELECT, INSERT ON TABLE public.customer_access_sync
    TO mecanica_atendimento_app;
GRANT UPDATE (revision, operation, pending) ON TABLE public.customer_access_sync
    TO mecanica_atendimento_app;
