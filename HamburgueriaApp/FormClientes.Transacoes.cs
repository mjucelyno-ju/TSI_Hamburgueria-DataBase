using System;
using System.Collections.Generic;
using System.Windows.Forms;


namespace HamburgueriaApp
{
    // Continuação da classe FormInicial (partial): só os testes de transação.
    public partial class FormInicial
    {
        // BOTÃO 1 - Pedido válido: termina em COMMIT.
        // ATENÇÃO: grava de verdade (pedido, itens, pagamento e baixa de estoque).
        private void btnPedidoTeste_Click(object sender, EventArgs e)
        {
            try
            {
                var itens = new List<ItemNovoPedido>
                {
                    new ItemNovoPedido { IdProduto = 1, Quantidade = 1 },
                    new ItemNovoPedido { IdProduto = 4, Quantidade = 1 }
                };

                ResultadoPedido r = PedidoService.RegistrarPedido(1, "Retirada", "Pix", itens);

                lblStatus.Text = "COMMIT: pedido " + r.IdPedido + " registrado. Total " + r.Total.ToString("C2");

                // Mostra o resultado no grid
                cmbTabelas.SelectedItem = "Pedidos";
                btnCarregar_Click(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                lblStatus.Text = "ROLLBACK: pedido não registrado.";
                MessageBox.Show(ex.Message, "Pedido não registrado",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // BOTÃO 2 - Falha provocada no meio da transação: termina em ROLLBACK.
        // O item 1 é válido, o item 2 (produto 99999) não existe. Nada pode ficar gravado.
        private void btnPedidoErro_Click(object sender, EventArgs e)
        {
            int pedidosAntes = Contar("SELECT COUNT(*) FROM pedidos");
            int estoqueAntes = Contar("SELECT COALESCE(SUM(quantidade_estoque), 0) FROM ingredientes");

            string motivo;
            try
            {
                var itens = new List<ItemNovoPedido>
                {
                    new ItemNovoPedido { IdProduto = 1, Quantidade = 1 },
                    new ItemNovoPedido { IdProduto = 99999, Quantidade = 1 }
                };

                PedidoService.RegistrarPedido(1, "Retirada", "Pix", itens);
                motivo = "(a falha não aconteceu; confira os IDs de produto)";
            }
            catch (Exception ex)
            {
                motivo = ex.Message;
            }

            int pedidosDepois = Contar("SELECT COUNT(*) FROM pedidos");
            int estoqueDepois = Contar("SELECT COALESCE(SUM(quantidade_estoque), 0) FROM ingredientes");

            lblStatus.Text = "ROLLBACK executado.";
            MessageBox.Show(
                "Falha provocada: " + motivo + "\n\n" +
                "Pedidos:  antes " + pedidosAntes + "  |  depois " + pedidosDepois + "\n" +
                "Estoque total:  antes " + estoqueAntes + "  |  depois " + estoqueDepois + "\n\n" +
                (pedidosAntes == pedidosDepois && estoqueAntes == estoqueDepois
                    ? "Nada foi gravado: a transação foi desfeita por completo (atomicidade)."
                    : "ATENÇÃO: os números mudaram; a transação não foi desfeita."),
                "Teste de ROLLBACK", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private int Contar(string sql)
        {
            using (var conn = Conexao.ObterConexao())
            {
                conn.Open();
                using (var cmd = new Npgsql.NpgsqlCommand(sql, conn))
                {
                    return Convert.ToInt32(cmd.ExecuteScalar());
                }
            }
        }
    }
}