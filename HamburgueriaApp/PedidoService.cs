using System;
using System.Collections.Generic;
using System.Data;
using Npgsql;

namespace HamburgueriaApp
{
    // Guarda os dados dos produtos adicionados ao pedido.
    public class ItemNovoPedido
    {
        public int IdProduto { get; set; }
        public int Quantidade { get; set; }
    }
    
    // Armazena o número do pedido e o valor total.
    public class ResultadoPedido
    {
        public int IdPedido { get; set; }
        public decimal Total { get; set; }
    }

    // Responsável por registrar o pedido e salvar todas as informações no banco.
    public static class PedidoService
    {
        public static ResultadoPedido RegistrarPedido(
            int idCliente, string tipoEntrega, string formaPagamento, IList<ItemNovoPedido> itens)
        {
            if (itens == null || itens.Count == 0)
                throw new ArgumentException("O pedido precisa ter pelo menos um item.");

            using (var conn = Conexao.ObterConexao())
            {
                conn.Open();

                // TCL: BEGIN
                using (var tx = conn.BeginTransaction(IsolationLevel.ReadCommitted))
                {
                    try
                    {
                        var resultado = ExecutarPedido(conn, tx, idCliente, tipoEntrega, formaPagamento, itens);

                        // TCL: COMMIT (torna tudo definitivo, de uma vez)
                        tx.Commit();
                        return resultado;
                    }
                    catch (PostgresException ex)
                    {
                        // TCL: ROLLBACK (desfaz tudo que foi feito desde o BEGIN)
                        Desfazer(tx);
                        throw new InvalidOperationException(TraduzirErro(ex), ex);
                    }
                    catch
                    {
                        Desfazer(tx);
                        throw;
                    }
                }
            }
        }

        private static ResultadoPedido ExecutarPedido(
            NpgsqlConnection conn, NpgsqlTransaction tx,
            int idCliente, string tipoEntrega, string formaPagamento, IList<ItemNovoPedido> itens)
        {
            // ISOLAMENTO: quando a coluna de ID não é automática, usamos MAX + 1. Esta trava impede que
            // duas vendas simultâneas calculem o mesmo número. SELECTs de outras telas continuam livres.
            using (var cmd = Comando(conn, tx,
                "LOCK TABLE pedidos, itens_do_pedido, pagamentos IN SHARE ROW EXCLUSIVE MODE"))
            {
                cmd.ExecuteNonQuery();
            }

            // O cliente existe?
            using (var cmd = Comando(conn, tx, "SELECT 1 FROM clientes WHERE id_clientes = @c"))
            {
                cmd.Parameters.AddWithValue("@c", idCliente);
                if (cmd.ExecuteScalar() == null)
                    throw new InvalidOperationException("Cliente " + idCliente + " não encontrado.");
            }

            // 1) Pedido
            int idPedido = Inserir(conn, tx, "pedidos", "id_pedidos",
                "id_clientes, status, tipo_de_entrega",
                "@c, 'Pendente', @t",
                p =>
                {
                    p.AddWithValue("@c", idCliente);
                    p.AddWithValue("@t", tipoEntrega);
                });

            decimal total = 0m;

            foreach (var item in itens)
            {
                if (item.Quantidade <= 0)
                    throw new InvalidOperationException("A quantidade deve ser maior que zero.");

                // 2) O preço vem SEMPRE do banco, nunca da tela (consistência dos dados)
                decimal preco;
                string nomeProduto;
                using (var cmd = Comando(conn, tx,
                    "SELECT nome, preco, disponivel FROM produtos WHERE id_produtos = @p"))
                {
                    cmd.Parameters.AddWithValue("@p", item.IdProduto);
                    using (var rd = cmd.ExecuteReader())
                    {
                        if (!rd.Read())
                            throw new InvalidOperationException("Produto " + item.IdProduto + " não encontrado.");

                        nomeProduto = rd.GetString(0);
                        preco = rd.GetDecimal(1);

                        // Convert.ToBoolean aceita tanto boolean quanto 0/1
                        if (!Convert.ToBoolean(rd.GetValue(2)))
                            throw new InvalidOperationException("O produto \"" + nomeProduto + "\" está indisponível.");
                    }
                }

                // 3) Item do pedido
                decimal precoItem = preco;
                Inserir(conn, tx, "itens_do_pedido", "id_item",
                    "id_pedidos, id_produtos, quantidade, preco_unitario",
                    "@pe, @pr, @q, @pu",
                    p =>
                    {
                        p.AddWithValue("@pe", idPedido);
                        p.AddWithValue("@pr", item.IdProduto);
                        p.AddWithValue("@q", item.Quantidade);
                        p.AddWithValue("@pu", precoItem);
                    });

                // 4) Verifica o estoque para dar uma mensagem clara (qual ingrediente falta)
                using (var cmd = Comando(conn, tx,
                    "SELECT i.nome FROM ingredientes i " +
                    "JOIN produto_ingrediente pri ON pri.id_ingredientes = i.id_ingredientes " +
                    "WHERE pri.id_produtos = @p AND i.quantidade_estoque < pri.quantidade_utilizada * @q " +
                    "LIMIT 1"))
                {
                    cmd.Parameters.AddWithValue("@p", item.IdProduto);
                    cmd.Parameters.AddWithValue("@q", item.Quantidade);
                    object faltando = cmd.ExecuteScalar();
                    if (faltando != null)
                        throw new InvalidOperationException(
                            "Estoque insuficiente de \"" + faltando + "\" para " + item.Quantidade +
                            "x " + nomeProduto + ".");
                }

                // 5) Baixa o estoque. Mesmo sem a verificação acima, o CHECK (quantidade_estoque >= 0)
                //    do banco recusaria o UPDATE: a regra é garantida pelo próprio banco.
                using (var cmd = Comando(conn, tx,
                    "UPDATE ingredientes i " +
                    "SET quantidade_estoque = i.quantidade_estoque - (pri.quantidade_utilizada * @q) " +
                    "FROM produto_ingrediente pri " +
                    "WHERE pri.id_ingredientes = i.id_ingredientes AND pri.id_produtos = @p"))
                {
                    cmd.Parameters.AddWithValue("@p", item.IdProduto);
                    cmd.Parameters.AddWithValue("@q", item.Quantidade);
                    cmd.ExecuteNonQuery();
                }

                total += preco * item.Quantidade;
            }

            total = Math.Round(total, 2);

            // 6) Pagamento (nasce como Pendente)
            decimal valorPago = total;
            Inserir(conn, tx, "pagamentos", "id_pagamentos",
                "id_pedidos, forma_pagamento, status_pagamento, valor_pago",
                "@pe, @f, 'Pendente', @v",
                p =>
                {
                    p.AddWithValue("@pe", idPedido);
                    p.AddWithValue("@f", formaPagamento);
                    p.AddWithValue("@v", valorPago);
                });

            return new ResultadoPedido { IdPedido = idPedido, Total = total };
        }

        // ---------- auxiliares ----------

        private static NpgsqlCommand Comando(NpgsqlConnection conn, NpgsqlTransaction tx, string sql)
        {
            // Todo comando da operação recebe a MESMA transação
            return new NpgsqlCommand(sql, conn, tx);
        }

        // Insere uma linha e devolve o ID dela.
        // - Se a coluna de ID é gerada pelo banco (IDENTITY / SERIAL / DEFAULT): não informa o ID
        //   e recupera o gerado com RETURNING.
        // - Se não é: calcula MAX + 1 (protegido pela trava LOCK TABLE).
        // tabela, colunaId, colunas e valores são constantes internas (nunca vêm do usuário).
        private static int Inserir(NpgsqlConnection conn, NpgsqlTransaction tx,
            string tabela, string colunaId, string colunas, string valores,
            Action<NpgsqlParameterCollection> parametros)
        {
            bool automatico = ColunaGeraIdSozinha(conn, tx, tabela, colunaId);
            int novoId = 0;
            string sql;

            if (automatico)
            {
                sql = "INSERT INTO " + tabela + " (" + colunas + ") VALUES (" + valores + ") " +
                      "RETURNING " + colunaId;
            }
            else
            {
                novoId = ProximoId(conn, tx, tabela, colunaId);
                sql = "INSERT INTO " + tabela + " (" + colunaId + ", " + colunas + ") " +
                      "VALUES (@novo_id, " + valores + ")";
            }

            using (var cmd = Comando(conn, tx, sql))
            {
                parametros(cmd.Parameters);

                if (automatico)
                    return Convert.ToInt32(cmd.ExecuteScalar());

                cmd.Parameters.AddWithValue("@novo_id", novoId);
                cmd.ExecuteNonQuery();
                return novoId;
            }
        }

        private static bool ColunaGeraIdSozinha(NpgsqlConnection conn, NpgsqlTransaction tx,
            string tabela, string coluna)
        {
            using (var cmd = Comando(conn, tx,
                "SELECT 1 FROM information_schema.columns " +
                "WHERE table_schema NOT IN ('pg_catalog', 'information_schema') " +
                "AND table_name = @t AND column_name = @c " +
                "AND (is_identity = 'YES' OR column_default IS NOT NULL) " +
                "LIMIT 1"))
            {
                cmd.Parameters.AddWithValue("@t", tabela);
                cmd.Parameters.AddWithValue("@c", coluna);
                return cmd.ExecuteScalar() != null;
            }
        }

        private static int ProximoId(NpgsqlConnection conn, NpgsqlTransaction tx, string tabela, string coluna)
        {
            using (var cmd = Comando(conn, tx,
                "SELECT COALESCE(MAX(" + coluna + "), 0) + 1 FROM " + tabela))
            {
                return Convert.ToInt32(cmd.ExecuteScalar());
            }
        }
        private static void Desfazer(NpgsqlTransaction tx)
        {
            try { tx.Rollback(); }
            catch (Exception) { /* conexão já caiu ou transação já encerrada: o banco desfaz sozinho */ }
        }

        private static string TraduzirErro(PostgresException ex)
        {
            switch (ex.SqlState)
            {
                case "23514": // check_violation
                    if (ex.ConstraintName != null && ex.ConstraintName.Contains("estoque"))
                        return "Estoque insuficiente para concluir o pedido.";
                    return "Um dado informado viola uma regra do banco (" + ex.ConstraintName + ").";
                case "23503": // foreign_key_violation.
                    return "Referência inválida: cliente ou produto inexistente.";
                case "23505": // unique_violation.
                    return "Registro duplicado.";
                case "40001": // serialization_failure
                case "40P01": // deadlock_detected
                    return "Outra operação estava usando os mesmos dados. Tente novamente.";
                default:
                    return "Erro no banco de dados: " + ex.MessageText;
            }
        }
    }
}